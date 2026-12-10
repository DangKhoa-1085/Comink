// Validator cho yêu cầu quản trị và báo cáo vi phạm (GĐ 5 & GĐ 7 Đợt 2).
using Comink.Application.Admin.Dtos;
using Comink.Domain.Admin;
using FluentValidation;

namespace Comink.Application.Admin.Validators;

/// <summary>Kiểm tra yêu cầu khóa tài khoản: lý do tùy chọn, tối đa 500 ký tự (khớp cột `locked_reason`).</summary>
public class LockUserRequestValidator : AbstractValidator<LockUserRequest>
{
    public LockUserRequestValidator()
    {
        RuleFor(x => x.Reason)
            .MaximumLength(AdminUserRules.MaxLockReasonLength)
            .WithMessage($"Lý do khóa tối đa {AdminUserRules.MaxLockReasonLength} ký tự.");
    }
}

/// <summary>Kiểm tra yêu cầu ẩn/khôi phục/xóa nội dung từ quản trị viên.</summary>
public class ModerationActionRequestValidator : AbstractValidator<ModerationActionRequest>
{
    public ModerationActionRequestValidator()
    {
        RuleFor(x => x.Reason)
            .MaximumLength(ModerationRules.MaxModerationReasonLength)
            .WithMessage($"Lý do tối đa {ModerationRules.MaxModerationReasonLength} ký tự.");
    }
}

/// <summary>Kiểm tra yêu cầu người dùng gửi báo cáo vi phạm.</summary>
public class CreateReportRequestValidator : AbstractValidator<CreateReportRequest>
{
    public CreateReportRequestValidator()
    {
        RuleFor(x => x.TargetType).IsInEnum();
        RuleFor(x => x.TargetId).NotEmpty();
        RuleFor(x => x.Reason).IsInEnum();
        RuleFor(x => x.Description)
            .MaximumLength(ModerationRules.MaxReportDescriptionLength)
            .WithMessage($"Mô tả báo cáo tối đa {ModerationRules.MaxReportDescriptionLength} ký tự.");
    }
}

/// <summary>Kiểm tra yêu cầu xử lý báo cáo vi phạm từ admin.</summary>
public class HandleReportRequestValidator : AbstractValidator<HandleReportRequest>
{
    public HandleReportRequestValidator()
    {
        RuleFor(x => x.Decision).IsInEnum();
        RuleFor(x => x.ContentAction).IsInEnum();
        RuleFor(x => x.Note)
            .MaximumLength(ModerationRules.MaxResolutionNoteLength)
            .WithMessage($"Ghi chú xử lý tối đa {ModerationRules.MaxResolutionNoteLength} ký tự.");
    }
}

/// <summary>Kiểm tra yêu cầu thêm từ khóa kiểm duyệt.</summary>
public class CreateBannedKeywordRequestValidator : AbstractValidator<CreateBannedKeywordRequest>
{
    public CreateBannedKeywordRequestValidator()
    {
        RuleFor(x => x.Keyword)
            .NotEmpty()
            .WithMessage("Vui lòng nhập từ khóa kiểm duyệt.")
            .MaximumLength(ModerationRules.MaxKeywordLength)
            .WithMessage($"Từ khóa tối đa {ModerationRules.MaxKeywordLength} ký tự.");

        RuleFor(x => x.Action).IsInEnum();
    }
}
