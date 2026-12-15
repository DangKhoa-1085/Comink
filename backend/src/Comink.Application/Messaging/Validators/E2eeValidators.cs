// FluentValidation cho các request thuộc nhóm E2EE (/api/e2ee).
using Comink.Application.Messaging.Dtos;
using Comink.Domain.Messaging;
using FluentValidation;

namespace Comink.Application.Messaging.Validators;

public class UpsertUserE2eeKeyRequestValidator : AbstractValidator<UpsertUserE2eeKeyRequest>
{
    public UpsertUserE2eeKeyRequestValidator()
    {
        RuleFor(x => x.PublicKeyJwk)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MaximumLength(E2eeRules.MaxPublicKeyLength);

        RuleFor(x => x.EncryptedPrivateKey)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MaximumLength(E2eeRules.MaxEncryptedPrivateKeyLength);

        RuleFor(x => x.KeySalt)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MaximumLength(E2eeRules.MaxSaltOrIvLength);

        RuleFor(x => x.KeyIv)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MaximumLength(E2eeRules.MaxSaltOrIvLength);

        RuleFor(x => x.KdfIterations)
            .Must(E2eeRules.IsValidIterations)
            .WithMessage($"Số vòng KDF phải nằm trong khoảng {E2eeRules.MinKdfIterations}–{E2eeRules.MaxKdfIterations}.");

        RuleFor(x => x.KeyFingerprint)
            .Must(E2eeRules.IsValidFingerprint)
            .WithMessage("Mã vân tay khóa E2EE không hợp lệ.");
    }
}

public class PublishConversationE2eeKeysRequestValidator : AbstractValidator<PublishConversationE2eeKeysRequest>
{
    public PublishConversationE2eeKeysRequestValidator()
    {
        RuleFor(x => x.KeyVersion)
            .GreaterThanOrEqualTo(1);

        RuleFor(x => x.SenderPublicKeyJwk)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MaximumLength(E2eeRules.MaxPublicKeyLength);

        RuleFor(x => x.Envelopes)
            .NotEmpty();

        RuleForEach(x => x.Envelopes).ChildRules(env =>
        {
            env.RuleFor(e => e.UserId).NotEmpty();
            env.RuleFor(e => e.WrappedKey).NotEmpty().MaximumLength(E2eeRules.MaxWrappedKeyLength);
            env.RuleFor(e => e.WrapIv).NotEmpty().MaximumLength(E2eeRules.MaxSaltOrIvLength);
        });
    }
}
