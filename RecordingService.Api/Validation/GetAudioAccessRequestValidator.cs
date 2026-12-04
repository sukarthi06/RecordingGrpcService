using FluentValidation;
using RecordingService.Api.Contracts;

namespace RecordingService.Api.Validation;

public sealed class GetAudioAccessRequestValidator : AbstractValidator<GetAudioAccessRequest>
{
    public GetAudioAccessRequestValidator()
    {
        RuleFor(x => x.RecordingId)
            .NotEmpty()
            .WithMessage("RecordingId cannot be empty.");
    }
}