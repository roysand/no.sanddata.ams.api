using Application.Common.Interfaces.External;
using Application.WaterHeaters;
using Domain.Common;
using Features.WaterHeaters.Services;
using NSubstitute;
using static Features.Tests.WaterHeaters.WaterHeaterTestData;

namespace Features.Tests.WaterHeaters;

/// <summary>One OSO state read per heater, shared 2 minutes, with the last good one as a fallback.</summary>
public class WaterHeaterStateCacheTests
{
    private static readonly WaterHeaterCredentials Credentials = new(LocationId, OsoSamples.DeviceId, OsoSamples.Key);

    private readonly IWaterHeaterClient _client = Substitute.For<IWaterHeaterClient>();
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 13, 21, 0, 0, TimeSpan.Zero));
    private readonly WaterHeaterStateCache _cache;

    public WaterHeaterStateCacheTests()
    {
        Answer(Result.Success(Reading()));
        _cache = StateCache(_client, _time);
    }

    private void Answer(Result<WaterHeaterReading> result) =>
        _client.GetStateAsync(Arg.Any<WaterHeaterCredentials>(), Arg.Any<CancellationToken>()).Returns(result);

    private void Fail(Error error) => Answer(Result.Failure<WaterHeaterReading>(error));

    private Task<Result<WaterHeaterReading>> Get() => _cache.GetAsync(Credentials, default);

    private int Calls() => _client.ReceivedCalls().Count();

    [Fact]
    public async Task AGoodRead_IsSharedFor2Minutes()
    {
        await Get();
        _time.Advance(TimeSpan.FromSeconds(119));
        await Get();
        Assert.Equal(1, Calls());

        _time.Advance(TimeSpan.FromSeconds(1));
        await Get();
        Assert.Equal(2, Calls());
    }

    [Fact]
    public async Task AFailure_IsSharedFor1Minute()
    {
        Fail(WaterHeaterErrors.Unavailable);

        Assert.Equal(WaterHeaterErrors.Unavailable, (await Get()).Error);
        _time.Advance(TimeSpan.FromSeconds(59));
        Assert.Equal(WaterHeaterErrors.Unavailable, (await Get()).Error);
        Assert.Equal(1, Calls());

        _time.Advance(TimeSpan.FromSeconds(1));
        await Get();
        Assert.Equal(2, Calls());
    }

    [Fact]
    public async Task WhenOsoIsUnavailable_TheLastGoodReadingIsUsedFor10Minutes()
    {
        WaterHeaterReading good = (await Get()).Value;
        Fail(WaterHeaterErrors.Unavailable);

        _time.Advance(TimeSpan.FromMinutes(2));
        Assert.Same(good, (await Get()).Value);
        _time.Advance(TimeSpan.FromMinutes(8));
        Assert.Same(good, (await Get()).Value);
        Assert.Equal(3, Calls());

        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(WaterHeaterErrors.Unavailable, (await Get()).Error);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OtherErrors_AreShownAtOnce(bool rejected)
    {
        await Get();
        Error error = rejected ? WaterHeaterErrors.Rejected : WaterHeaterErrors.InvalidResponse;
        Fail(error);
        _time.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal(error, (await Get()).Error);
    }

    [Fact]
    public async Task AfterForget_OsoIsReadAgain_AndTheLastGoodReadingIsGone()
    {
        await Get();
        Fail(WaterHeaterErrors.Unavailable);
        _cache.Forget(LocationId);

        Assert.Equal(WaterHeaterErrors.Unavailable, (await Get()).Error);
        Assert.Equal(2, Calls());
    }

    [Fact]
    public async Task AReadRunningDuringForget_IsNotKept()
    {
        var before = new TaskCompletionSource<Result<WaterHeaterReading>>();
        _client.GetStateAsync(Arg.Any<WaterHeaterCredentials>(), Arg.Any<CancellationToken>()).Returns(before.Task);
        Task<Result<WaterHeaterReading>> running = Get();

        _cache.Forget(LocationId);
        before.SetResult(Result.Success(Reading()));
        await running;

        Assert.Null(_cache.Recent(LocationId, TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public async Task CallsWhileAReadIsRunning_WaitForThatRead_AndOneLeavingDoesNotCancelIt()
    {
        var pending = new TaskCompletionSource<Result<WaterHeaterReading>>();
        _client.GetStateAsync(Arg.Any<WaterHeaterCredentials>(), Arg.Any<CancellationToken>()).Returns(pending.Task);
        using var gone = new CancellationTokenSource();

        Task<Result<WaterHeaterReading>> leaving = _cache.GetAsync(Credentials, gone.Token);
        Task<Result<WaterHeaterReading>> staying = Get();
        await gone.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => leaving);
        pending.SetResult(Result.Success(Reading()));

        Assert.True((await staying).IsSuccess);
        await _client.Received(1).GetStateAsync(Credentials, CancellationToken.None);
    }

    [Fact]
    public async Task AnException_IsUnavailable()
    {
        _client.GetStateAsync(Arg.Any<WaterHeaterCredentials>(), Arg.Any<CancellationToken>())
            .Returns<Task<Result<WaterHeaterReading>>>(_ => throw new InvalidOperationException("boom"));

        Assert.Equal(WaterHeaterErrors.Unavailable, (await Get()).Error);
    }

    [Fact]
    public async Task TwoHeaters_AreReadSeparately()
    {
        await Get();
        await _cache.GetAsync(Credentials with { LocationId = Guid.NewGuid() }, default);

        Assert.Equal(2, Calls());
    }

    [Fact]
    public async Task Recent_GivesOnlyAReadingReadWithinTheAge_AndNeverCallsOso()
    {
        var minute = TimeSpan.FromMinutes(1);
        Assert.Null(_cache.Recent(LocationId, minute));
        Assert.Equal(0, Calls());

        await Get();
        _time.Advance(TimeSpan.FromSeconds(59));
        Assert.NotNull(_cache.Recent(LocationId, minute));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(_cache.Recent(LocationId, minute));
        Assert.Equal(1, Calls());
    }

    [Fact]
    public async Task Recent_DoesNotTakeAFallbackForANewReading()
    {
        await Get();
        Fail(WaterHeaterErrors.Unavailable);
        _time.Advance(TimeSpan.FromMinutes(2));
        Assert.True((await Get()).IsSuccess);

        Assert.Null(_cache.Recent(LocationId, TimeSpan.FromMinutes(1)));
    }
}
