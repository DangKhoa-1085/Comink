// FluentValidation cho các request thuộc nhóm AI (/api/ai).
using Comink.Application.Ai.Dtos;
using Comink.Domain.Ai;
using FluentValidation;

namespace Comink.Application.Ai.Validators;

public class SendAiChatRequestValidator : AbstractValidator<SendAiChatRequest>
{
    public SendAiChatRequestValidator()
    {
        RuleFor(x => x.Message)
            .NotEmpty()
            .WithMessage("Vui lòng nhập nội dung tin nhắn.")
            .MaximumLength(AiRules.MaxPromptLength)
            .WithMessage($"Tin nhắn tối đa {AiRules.MaxPromptLength} ký tự.");
    }
}

public class WritingAssistRequestValidator : AbstractValidator<WritingAssistRequest>
{
    private static readonly HashSet<string> AllowedTones = new(StringComparer.OrdinalIgnoreCase)
    {
        "Friendly", "Professional", "Funny", "Concise"
    };

    public WritingAssistRequestValidator()
    {
        RuleFor(x => x.Topic)
            .NotEmpty()
            .WithMessage("Vui lòng nhập ý tưởng hoặc chủ đề bài viết.")
            .MaximumLength(AiRules.MaxPromptLength)
            .WithMessage($"Chủ đề tối đa {AiRules.MaxPromptLength} ký tự.");

        RuleFor(x => x.Tone)
            .Must(t => string.IsNullOrWhiteSpace(t) || AllowedTones.Contains(t.Trim()))
            .WithMessage("Giọng điệu không hợp lệ.");
    }
}

public class SummarizeConversationRequestValidator : AbstractValidator<SummarizeConversationRequest>
{
    public SummarizeConversationRequestValidator()
    {
        RuleFor(x => x.MessageCount)
            .InclusiveBetween(AiRules.MinSummarizeMessages, AiRules.MaxSummarizeMessages)
            .When(x => x.MessageCount.HasValue)
            .WithMessage($"Số lượng tin tóm tắt phải từ {AiRules.MinSummarizeMessages} đến {AiRules.MaxSummarizeMessages}.");
    }
}
