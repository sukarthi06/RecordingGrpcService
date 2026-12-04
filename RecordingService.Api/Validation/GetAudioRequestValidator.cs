using FluentValidation;
using RecordingService.Api.Contracts;

namespace RecordingService.Api.Validation;

public sealed class GetAudioRequestValidator : AbstractValidator<GetAudioRequest>
{
    public GetAudioRequestValidator()
    {
        RuleFor(x => x.RecordingId)
            .NotEmpty()
            .WithMessage("RecordingId cannot be empty.");
    }
}