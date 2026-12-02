using System.ComponentModel.DataAnnotations;

namespace PayFlow.Api.Contracts;

/// <summary>Ensures a Guid property is not <see cref="Guid.Empty"/>.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class NonEmptyGuidAttribute : ValidationAttribute
{
    public NonEmptyGuidAttribute() : base("The {0} field must be a non-empty GUID.") { }

    public override bool IsValid(object? value) =>
        value is Guid guid && guid != Guid.Empty;
}
