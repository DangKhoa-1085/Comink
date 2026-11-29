// Validator cho nhóm Album ảnh/video ([NC] mục 3.4).
using Comink.Application.Social.Dtos;
using FluentValidation;

namespace Comink.Application.Social.Validators;

/// <summary>Kiểm tra dữ liệu tạo album.</summary>
public class CreateAlbumRequestValidator : AbstractValidator<CreateAlbumRequest>
{
    public CreateAlbumRequestValidator()
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Tiêu đề album không được để trống.")
            .MaximumLength(AlbumLimits.MaxTitleLength)
            .WithMessage($"Tiêu đề album tối đa {AlbumLimits.MaxTitleLength} ký tự.");

        RuleFor(x => x.Description)
            .MaximumLength(AlbumLimits.MaxDescriptionLength)
            .WithMessage($"Mô tả album tối đa {AlbumLimits.MaxDescriptionLength} ký tự.");

        RuleFor(x => x.Visibility)
            .Must(value => value is null || PostLimits.VisibilityValues.Contains(value))
            .WithMessage("Phạm vi hiển thị chỉ nhận Public, Friends hoặc OnlyMe.");
    }
}

/// <summary>Kiểm tra dữ liệu cập nhật album.</summary>
public class UpdateAlbumRequestValidator : AbstractValidator<UpdateAlbumRequest>
{
    public UpdateAlbumRequestValidator()
    {
        RuleFor(x => x.Title)
            .Must(value => value is null || !string.IsNullOrWhiteSpace(value))
            .WithMessage("Tiêu đề album không được để trống.")
            .MaximumLength(AlbumLimits.MaxTitleLength)
            .WithMessage($"Tiêu đề album tối đa {AlbumLimits.MaxTitleLength} ký tự.");

        RuleFor(x => x.Description)
            .MaximumLength(AlbumLimits.MaxDescriptionLength)
            .WithMessage($"Mô tả album tối đa {AlbumLimits.MaxDescriptionLength} ký tự.");

        RuleFor(x => x.Visibility)
            .Must(value => value is null || PostLimits.VisibilityValues.Contains(value))
            .WithMessage("Phạm vi hiển thị chỉ nhận Public, Friends hoặc OnlyMe.");
    }
}

/// <summary>Kiểm tra danh sách media thêm vào album.</summary>
public class AddAlbumItemsRequestValidator : AbstractValidator<AddAlbumItemsRequest>
{
    public AddAlbumItemsRequestValidator()
    {
        RuleFor(x => x.MediaIds)
            .NotEmpty().WithMessage("Cần chọn ít nhất một ảnh hoặc video.")
            .Must(ids => ids.Count <= AlbumLimits.MaxItemsPerBatch)
            .WithMessage($"Chỉ thêm tối đa {AlbumLimits.MaxItemsPerBatch} mục mỗi lần.");
    }
}
