using FastEndpoints;
using Features.Meters.Endpoints;
using FluentValidation;

namespace Features.Meters.Validators;

public class SetMeterActiveValidator : Validator<SetMeterActiveRequest>
{
    public SetMeterActiveValidator() => RuleFor(x => x.IsActive).NotNull().WithMessage("isActive is required");
}
