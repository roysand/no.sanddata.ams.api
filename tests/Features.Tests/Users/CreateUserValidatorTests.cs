using Features.Users.Endpoints;
using Features.Users.Validators;
using FluentValidation.Results;

namespace Features.Tests.Users;

public class CreateUserValidatorTests
{
    private readonly CreateUserValidator _validator = new();

    private static CreateUserRequest Request(string? role) =>
        new("New", "Person", "new@example.com", "Passw0rd!x", role);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("User")]
    [InlineData("PowerUser")]
    [InlineData("poweruser")]
    [InlineData(" User ")]
    public void Role_IsOptionalAndAcceptsUserOrPowerUser(string? role) =>
        Assert.True(_validator.Validate(Request(role)).IsValid);

    [Theory]
    [InlineData("Admin")]
    [InlineData("Owner")]
    [InlineData("User,PowerUser")]
    public void Role_RejectsAnythingElse(string role)
    {
        ValidationResult result = _validator.Validate(Request(role));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage == "Role must be User or PowerUser");
    }
}
