// Validator cho request của module Nhắn tin. Kiểm tra hình thức; quy tắc nghiệp vụ nằm ở service.
using Comink.Application.Messaging.Dtos;
using Comink.Domain.Messaging;
using FluentValidation;

namespace Comink.Application.Messaging.Validators;

/// <summary>Kiểm tra yêu cầu mở hội thoại 1–1.</summary>
public class CreateDirectConversationRequestValidator : AbstractValidator<CreateDirectConversationRequest>
{
    public CreateDirectConversationRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().WithMessage("UserId là bắt buộc.");
    }
}

/// <summary>Kiểm tra yêu cầu tạo nhóm chat (tên + số người mời). Quy tắc nghiệp vụ ở service.</summary>
public class CreateGroupConversationRequestValidator : AbstractValidator<CreateGroupConversationRequest>
{
    public CreateGroupConversationRequestValidator()
    {
        RuleFor(x => x.Name)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("Tên nhóm là bắt buộc.")
            .MaximumLength(ConversationRules.MaxGroupTitleLength)
            .WithMessage($"Tên nhóm tối đa {ConversationRules.MaxGroupTitleLength} ký tự.");

        RuleFor(x => x.ParticipantIds)
            .NotEmpty()
            .WithMessage($"Nhóm cần ít nhất {ConversationRules.MinGroupMembers - 1} người được mời.");
    }
}

/// <summary>Kiểm tra yêu cầu cập nhật tên/avatar nhóm chat.</summary>
public class UpdateGroupConversationRequestValidator : AbstractValidator<UpdateGroupConversationRequest>
{
    public UpdateGroupConversationRequestValidator()
    {
        RuleFor(x => x.Title)
            .Must(title => !string.IsNullOrWhiteSpace(title) && title.Trim().Length <= ConversationRules.MaxGroupTitleLength)
            .When(x => x.Title is not null)
            .WithMessage($"Tên nhóm không được rỗng và tối đa {ConversationRules.MaxGroupTitleLength} ký tự.");

        RuleFor(x => x.AvatarUrl)
            .MaximumLength(500)
            .WithMessage("URL ảnh đại diện tối đa 500 ký tự.")
            .Must(IsValidAvatarUrl)
            .When(x => !string.IsNullOrEmpty(x.AvatarUrl))
            .WithMessage("URL ảnh đại diện nhóm không hợp lệ.");
    }

    private static bool IsValidAvatarUrl(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return true;
        }

        if (url.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}

/// <summary>Kiểm tra danh sách thành viên muốn thêm vào nhóm.</summary>
public class AddGroupMembersRequestValidator : AbstractValidator<AddGroupMembersRequest>
{
    public AddGroupMembersRequestValidator()
    {
        RuleFor(x => x.MemberIds)
            .NotEmpty()
            .WithMessage("Phải chọn ít nhất 1 thành viên để thêm vào nhóm.")
            .Must(ids => ids.Count <= ConversationRules.MaxGroupMembers)
            .WithMessage($"Mỗi nhóm tối đa {ConversationRules.MaxGroupMembers} thành viên.");
    }
}

/// <summary>Kiểm tra yêu cầu gửi tin nhắn (giới hạn độ dài và số tệp).</summary>
public class SendMessageRequestValidator : AbstractValidator<SendMessageRequest>
{
    public SendMessageRequestValidator()
    {
        RuleFor(x => x.ClientMessageId)
            .NotEmpty()
            .WithMessage("ClientMessageId là bắt buộc (dùng để chống gửi trùng).");

        RuleFor(x => x.Content)
            .Must((req, content) => MessageRules.IsContentLengthValid(content, req.IsEncrypted))
            .WithMessage($"Nội dung vượt quá giới hạn cho phép ({MessageRules.MaxContentLength} ký tự thường hoặc {MessageRules.MaxEncryptedContentLength} ký tự E2EE).");

        RuleFor(x => x.MediaIds)
            .Must(ids => ids is null || ids.Count <= MessageRules.MaxAttachments)
            .WithMessage($"Mỗi tin tối đa {MessageRules.MaxAttachments} tệp.");
    }
}

/// <summary>Kiểm tra yêu cầu đánh dấu đã đọc (NC Giai đoạn 7).</summary>
public class MarkReadRequestValidator : AbstractValidator<MarkReadRequest>
{
    public MarkReadRequestValidator()
    {
        RuleFor(x => x.MessageId).NotEmpty().WithMessage("MessageId là bắt buộc.");
    }
}

/// <summary>Kiểm tra yêu cầu chỉnh sửa tin (NC Giai đoạn 7 — Ưu tiên 2).</summary>
public class EditMessageRequestValidator : AbstractValidator<EditMessageRequest>
{
    public EditMessageRequestValidator()
    {
        // Cho phép rỗng khi tin chỉ có tệp: service kiểm tra "phải còn nội dung hoặc tệp".
        RuleFor(x => x.Content)
            .Must((req, content) => MessageRules.IsContentLengthValid(content, req.IsEncrypted))
            .WithMessage($"Nội dung vượt quá giới hạn cho phép ({MessageRules.MaxContentLength} ký tự thường hoặc {MessageRules.MaxEncryptedContentLength} ký tự E2EE).");
    }
}

/// <summary>Kiểm tra hình thức yêu cầu thả cảm xúc; danh mục hợp lệ do service kiểm tra.</summary>
public class ReactionRequestValidator : AbstractValidator<ReactionRequest>
{
    public ReactionRequestValidator()
    {
        RuleFor(x => x.Reaction)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("Reaction là bắt buộc.")
            .MaximumLength(16)
            .WithMessage("Reaction không hợp lệ.");
    }
}

/// <summary>Kiểm tra yêu cầu chuyển tiếp tin (NC Ưu tiên 2).</summary>
public class ForwardMessageRequestValidator : AbstractValidator<ForwardMessageRequest>
{
    public ForwardMessageRequestValidator()
    {
        RuleFor(x => x.SourceMessageId).NotEmpty().WithMessage("SourceMessageId là bắt buộc.");
        RuleFor(x => x.ClientMessageId)
            .NotEmpty()
            .WithMessage("ClientMessageId là bắt buộc (dùng để chống gửi trùng).");
    }
}

/// <summary>Kiểm tra yêu cầu tắt thông báo; danh sách thời hạn lấy từ domain.</summary>
public class MuteConversationRequestValidator : AbstractValidator<MuteConversationRequest>
{
    public MuteConversationRequestValidator()
    {
        RuleFor(x => x.Duration)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("Duration là bắt buộc.")
            .Must(MuteRules.IsValidDuration)
            .WithMessage("Duration phải là Off, OneHour, EightHours, OneWeek hoặc Forever.");
    }
}

/// <summary>Kiểm tra yêu cầu gán/bỏ thẻ phân loại hội thoại.</summary>
public class SetConversationCategoryRequestValidator : AbstractValidator<SetConversationCategoryRequest>
{
    public SetConversationCategoryRequestValidator()
    {
        RuleFor(x => x.Category)
            .Must(ConversationRules.IsValidCategory)
            .WithMessage("Category không hợp lệ.");
    }
}

/// <summary>Kiểm tra yêu cầu ẩn/bỏ ẩn hội thoại (PIN 4 số nếu có).</summary>
public class HideConversationRequestValidator : AbstractValidator<HideConversationRequest>
{
    public HideConversationRequestValidator()
    {
        RuleFor(x => x.Pin)
            .Must(ConversationRules.IsValidHiddenPin)
            .When(x => !string.IsNullOrEmpty(x.Pin))
            .WithMessage("Mã PIN phải gồm đúng 4 chữ số.");
    }
}

/// <summary>Kiểm tra yêu cầu xác thực mã PIN hộp thoại ẩn.</summary>
public class VerifyHiddenPinRequestValidator : AbstractValidator<VerifyHiddenPinRequest>
{
    public VerifyHiddenPinRequestValidator()
    {
        RuleFor(x => x.Pin)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("Mã PIN là bắt buộc.")
            .Must(ConversationRules.IsValidHiddenPin)
            .WithMessage("Mã PIN phải gồm đúng 4 chữ số.");
    }
}

/// <summary>Kiểm tra yêu cầu đổi mã PIN hộp thoại ẩn.</summary>
public class ChangeHiddenPinRequestValidator : AbstractValidator<ChangeHiddenPinRequest>
{
    public ChangeHiddenPinRequestValidator()
    {
        RuleFor(x => x.CurrentPin)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("Mã PIN hiện tại là bắt buộc.")
            .Must(ConversationRules.IsValidHiddenPin)
            .WithMessage("Mã PIN hiện tại phải gồm đúng 4 chữ số.");

        RuleFor(x => x.NewPin)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("Mã PIN mới là bắt buộc.")
            .Must(ConversationRules.IsValidHiddenPin)
            .WithMessage("Mã PIN mới phải gồm đúng 4 chữ số.");
    }
}
