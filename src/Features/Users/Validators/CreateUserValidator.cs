using Domain.Common;
using FastEndpoints;
using Features.Users.Endpoints;
using FluentValidation;

namespace Features.Users.Validators;

public class CreateUserValidator : Validator<CreateUserRequest>
{
    public CreateUserValidator()
    {
        RuleFor(x => x.FirstName)
            .NotEmpty().WithMessage("First name is required")
            .MaximumLength(100).WithMessage("First name must not exceed 100 characters");

        RuleFor(x => x.LastName)
            .NotEmpty().WithMessage("Last name is required")
            .MaximumLength(100).WithMessage("Last name must not exceed 100 characters");

        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required")
            .EmailAddress().WithMessage("A valid email is required")
            .MaximumLength(255).WithMessage("Email must not exceed 255 characters");

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Password is required")
            .MinimumLength(10).WithMessage("Password must be at least 10 characters")
            .Matches(@"[A-Z]").WithMessage("Password must contain at least one uppercase letter")
            .Matches(@"[a-z]").WithMessage("Password must contain at least one lowercase letter")
            .Matches(@"[0-9]").WithMessage("Password must contain at least one number");

        RuleFor(x => x.Role)
            .Must(role => string.IsNullOrWhiteSpace(role)
                          || string.Equals(role.Trim(), RoleNames.User, StringComparison.OrdinalIgnoreCase)
                          || string.Equals(role.Trim(), RoleNames.PowerUser, StringComparison.OrdinalIgnoreCase))
            .WithMessage("Role must be User or PowerUser");
    }
}
