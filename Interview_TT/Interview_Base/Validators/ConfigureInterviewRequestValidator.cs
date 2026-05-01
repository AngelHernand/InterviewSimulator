using FluentValidation;
using Interview_Base.DTOs.Interview;

namespace Interview_Base.Validators;

public class ConfigureInterviewRequestValidator : AbstractValidator<ConfigureInterviewRequestDto>
{
    private static readonly string[] NivelesValidos = { "Junior", "Mid", "Senior" };
    private static readonly string[] TiposValidos = { "tecnica", "behavioral", "mixta" };

    public ConfigureInterviewRequestValidator()
    {
        RuleFor(x => x.ProfileId)
            .GreaterThan(0).WithMessage("Debe seleccionar un perfil válido.");

        RuleFor(x => x.Level)
            .NotEmpty().WithMessage("El nivel es obligatorio.")
            .Must(l => NivelesValidos.Contains(l, StringComparer.OrdinalIgnoreCase))
            .WithMessage("El nivel debe ser 'Junior', 'Mid' o 'Senior'.");

        RuleFor(x => x.TipoEntrevista)
            .NotEmpty().WithMessage("El tipo de entrevista es obligatorio.")
            .Must(t => TiposValidos.Contains(t, StringComparer.OrdinalIgnoreCase))
            .WithMessage("El tipo de entrevista debe ser 'tecnica', 'behavioral' o 'mixta'.");

        RuleFor(x => x.SelectedTechnologyIds)
            .NotNull().WithMessage("Las tecnologías seleccionadas son obligatorias.")
            .Must(ids => ids != null && ids.Count > 0)
            .WithMessage("Selecciona al menos una tecnología.")
            .When(x => !string.Equals(x.TipoEntrevista, "behavioral", StringComparison.OrdinalIgnoreCase));

        RuleFor(x => x.DuracionMinutos)
            .InclusiveBetween(5, 180)
            .WithMessage("La duración debe estar entre 5 y 180 minutos.");
    }
}
