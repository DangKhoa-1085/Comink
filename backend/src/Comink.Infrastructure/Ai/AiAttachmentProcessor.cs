// Kiểm tra định dạng, magic bytes và trích xuất nội dung tệp đính kèm cho Trợ lý AI.
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Comink.Application.Ai.Dtos;
using Comink.Application.Common;
using Comink.Application.Common.Interfaces;
using Comink.Domain.Ai;

namespace Comink.Infrastructure.Ai;

/// <summary>Kết quả sau khi xác thực và chuẩn hóa tệp gửi cho mô hình AI.</summary>
public sealed record ProcessedAiAttachment(
    string SafeFileName,
    AiInlineAttachment? InlineAttachment,
    string? ExtractedText);

/// <summary>
/// Xác thực kích thước, định dạng, magic bytes và trích xuất nội dung văn bản (với TXT/CSV/JSON/DOCX/XLSX)
/// hoặc giữ dữ liệu đa phương thức (Ảnh/PDF) để gửi cho <see cref="IAiProvider"/>.
/// </summary>
public static class AiAttachmentProcessor
{
    private const long MaxZipExtractedBytes = 15L * 1024 * 1024;
    private const int MaxXlsxSheets = 10;

    private static readonly Dictionary<string, string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif"
    };

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".csv", ".tsv", ".json", ".xml", ".yaml", ".yml", ".log",
        ".cs", ".ts", ".tsx", ".js", ".jsx", ".py", ".java", ".c", ".cpp", ".h", ".sql", ".html", ".css"
    };

    private static readonly XNamespace WordNs = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace SpreadsheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    public static OperationResult<ProcessedAiAttachment> Process(AiAttachmentInput input)
    {
        if (input is null || input.Data is null || input.Data.Length == 0)
        {
            return OperationResult<ProcessedAiAttachment>.Failure(ErrorCodes.AiAttachmentUnsupported);
        }

        if (input.Data.LongLength > AiRules.MaxAttachmentBytes)
        {
            return OperationResult<ProcessedAiAttachment>.Failure(ErrorCodes.AiAttachmentTooLarge);
        }

        var safeName = Path.GetFileName(input.FileName ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(safeName))
        {
            safeName = "attachment";
        }
        if (safeName.Length > 120)
        {
            safeName = safeName[..120];
        }

        var ext = Path.GetExtension(safeName);
        if (string.IsNullOrEmpty(ext))
        {
            return OperationResult<ProcessedAiAttachment>.Failure(ErrorCodes.AiAttachmentUnsupported);
        }

        var bytes = input.Data;

        if (ImageExtensions.TryGetValue(ext, out var imageMime))
        {
            if (!HasValidImageMagicBytes(ext, bytes))
            {
                return OperationResult<ProcessedAiAttachment>.Failure(ErrorCodes.AiAttachmentUnsupported);
            }

            return OperationResult<ProcessedAiAttachment>.Success(
                new ProcessedAiAttachment(safeName, new AiInlineAttachment(imageMime, bytes), null));
        }

        if (string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            if (!HasPrefix(bytes, "%PDF"u8))
            {
                return OperationResult<ProcessedAiAttachment>.Failure(ErrorCodes.AiAttachmentUnsupported);
            }

            return OperationResult<ProcessedAiAttachment>.Success(
                new ProcessedAiAttachment(safeName, new AiInlineAttachment("application/pdf", bytes), null));
        }

        if (string.Equals(ext, ".docx", StringComparison.OrdinalIgnoreCase))
        {
            var text = TryExtractDocxText(bytes);
            if (string.IsNullOrWhiteSpace(text))
            {
                return OperationResult<ProcessedAiAttachment>.Failure(ErrorCodes.AiAttachmentUnsupported);
            }

            return OperationResult<ProcessedAiAttachment>.Success(
                new ProcessedAiAttachment(safeName, null, TruncateText(text)));
        }

        if (string.Equals(ext, ".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            var text = TryExtractXlsxText(bytes);
            if (string.IsNullOrWhiteSpace(text))
            {
                return OperationResult<ProcessedAiAttachment>.Failure(ErrorCodes.AiAttachmentUnsupported);
            }

            return OperationResult<ProcessedAiAttachment>.Success(
                new ProcessedAiAttachment(safeName, null, TruncateText(text)));
        }

        if (TextExtensions.Contains(ext))
        {
            if (ContainsNullByte(bytes))
            {
                return OperationResult<ProcessedAiAttachment>.Failure(ErrorCodes.AiAttachmentUnsupported);
            }

            var decoded = DecodeUtf8Text(bytes);
            if (string.IsNullOrWhiteSpace(decoded))
            {
                return OperationResult<ProcessedAiAttachment>.Failure(ErrorCodes.AiAttachmentUnsupported);
            }

            return OperationResult<ProcessedAiAttachment>.Success(
                new ProcessedAiAttachment(safeName, null, TruncateText(decoded)));
        }

        return OperationResult<ProcessedAiAttachment>.Failure(ErrorCodes.AiAttachmentUnsupported);
    }

    private static ReadOnlySpan<byte> PngMagic => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static bool HasValidImageMagicBytes(string ext, ReadOnlySpan<byte> data) =>
        ext.ToLowerInvariant() switch
        {
            ".png" => data.Length >= 8 && data[..8].SequenceEqual(PngMagic),
            ".jpg" or ".jpeg" => data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF,
            ".gif" => HasPrefix(data, "GIF87a"u8) || HasPrefix(data, "GIF89a"u8),
            ".webp" => data.Length >= 12 &&
                       HasPrefix(data, "RIFF"u8) &&
                       data[8..12].SequenceEqual("WEBP"u8),
            _ => false
        };

    private static bool HasPrefix(ReadOnlySpan<byte> data, ReadOnlySpan<byte> prefix) =>
        data.Length >= prefix.Length && data[..prefix.Length].SequenceEqual(prefix);

    private static bool IsZipArchive(ReadOnlySpan<byte> data) =>
        data.Length >= 4 && data[0] == 'P' && data[1] == 'K' && (data[2] == 3 || data[2] == 5 || data[2] == 7);

    private static bool ContainsNullByte(ReadOnlySpan<byte> data) =>
        data.IndexOf((byte)0) >= 0;

    private static string DecodeUtf8Text(byte[] bytes)
    {
        var text = Encoding.UTF8.GetString(bytes);
        return text.TrimStart('\uFEFF');
    }

    private static string? TryExtractDocxText(byte[] bytes)
    {
        if (!IsZipArchive(bytes))
        {
            return null;
        }

        try
        {
            using var ms = new MemoryStream(bytes, writable: false);
            using var archive = new ZipArchive(ms, ZipArchiveMode.Read);
            var docEntry = archive.GetEntry("word/document.xml");
            if (docEntry is null)
            {
                return null;
            }

            long remainingBudget = MaxZipExtractedBytes;
            var doc = LoadXmlSafely(docEntry, ref remainingBudget);
            if (doc?.Root is null)
            {
                return null;
            }

            var sb = new StringBuilder();
            foreach (var paragraph in doc.Root.Descendants(WordNs + "p"))
            {
                var line = string.Concat(paragraph.Descendants(WordNs + "t").Select(t => t.Value));
                if (!string.IsNullOrWhiteSpace(line))
                {
                    sb.AppendLine(line);
                }

                if (sb.Length >= AiRules.MaxExtractedTextLength)
                {
                    break;
                }
            }

            return sb.ToString();
        }
        catch
        {
            return null;
        }
    }

    private static string? TryExtractXlsxText(byte[] bytes)
    {
        if (!IsZipArchive(bytes))
        {
            return null;
        }

        try
        {
            using var ms = new MemoryStream(bytes, writable: false);
            using var archive = new ZipArchive(ms, ZipArchiveMode.Read);

            long remainingBudget = MaxZipExtractedBytes;
            var sharedStrings = ReadSharedStrings(archive, ref remainingBudget);

            var sheetEntries = archive.Entries
                .Where(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase) &&
                            e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase)
                .Take(MaxXlsxSheets)
                .ToList();

            if (sheetEntries.Count == 0)
            {
                return null;
            }

            var sb = new StringBuilder();
            foreach (var entry in sheetEntries)
            {
                var doc = LoadXmlSafely(entry, ref remainingBudget);
                if (doc?.Root is null)
                {
                    continue;
                }

                sb.AppendLine($"### Sheet: {Path.GetFileNameWithoutExtension(entry.Name)}");

                foreach (var row in doc.Root.Descendants(SpreadsheetNs + "row"))
                {
                    var cells = new List<string>();
                    foreach (var cell in row.Elements(SpreadsheetNs + "c"))
                    {
                        var cellText = ReadCellText(cell, sharedStrings);
                        cells.Add(cellText);
                    }

                    if (cells.Any(c => !string.IsNullOrEmpty(c)))
                    {
                        sb.AppendLine(string.Join('\t', cells));
                    }

                    if (sb.Length >= AiRules.MaxExtractedTextLength)
                    {
                        break;
                    }
                }

                if (sb.Length >= AiRules.MaxExtractedTextLength)
                {
                    break;
                }
            }

            return sb.ToString();
        }
        catch
        {
            return null;
        }
    }

    private static List<string> ReadSharedStrings(ZipArchive archive, ref long remainingBudget)
    {
        var result = new List<string>();
        var entry = archive.GetEntry("xl/sharedStrings.xml");
        if (entry is null)
        {
            return result;
        }

        var doc = LoadXmlSafely(entry, ref remainingBudget);
        if (doc?.Root is null)
        {
            return result;
        }

        foreach (var si in doc.Root.Elements(SpreadsheetNs + "si"))
        {
            result.Add(string.Concat(si.Descendants(SpreadsheetNs + "t").Select(t => t.Value)));
        }

        return result;
    }

    private static string ReadCellText(XElement cell, IReadOnlyList<string> sharedStrings)
    {
        var type = cell.Attribute("t")?.Value;
        if (string.Equals(type, "inlineStr", StringComparison.Ordinal))
        {
            return string.Concat(cell.Descendants(SpreadsheetNs + "t").Select(t => t.Value));
        }

        var value = cell.Element(SpreadsheetNs + "v")?.Value;
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (string.Equals(type, "s", StringComparison.Ordinal) &&
            int.TryParse(value, out var idx) &&
            idx >= 0 &&
            idx < sharedStrings.Count)
        {
            return sharedStrings[idx];
        }

        return value;
    }

    private static XDocument? LoadXmlSafely(ZipArchiveEntry entry, ref long remainingBudget)
    {
        if (entry.Length > remainingBudget)
        {
            return null;
        }

        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            remainingBudget -= read;
            if (remainingBudget < 0)
            {
                throw new InvalidDataException("Extracted archive content exceeded safety budget.");
            }
            buffer.Write(chunk, 0, read);
        }

        buffer.Position = 0;
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreWhitespace = true
        };

        using var reader = XmlReader.Create(buffer, settings);
        return XDocument.Load(reader);
    }

    private static string TruncateText(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length <= AiRules.MaxExtractedTextLength)
        {
            return trimmed;
        }

        return $"{trimmed[..AiRules.MaxExtractedTextLength]}\n...(đã cắt bớt do tệp dài)";
    }
}
