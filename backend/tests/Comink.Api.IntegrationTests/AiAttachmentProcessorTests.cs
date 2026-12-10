// Unit test cho AiAttachmentProcessor (xác thực magic bytes, dung lượng và trích văn bản TXT/CSV/DOCX/XLSX).
using System.IO.Compression;
using System.Text;
using Comink.Application.Ai.Dtos;
using Comink.Application.Common;
using Comink.Domain.Ai;
using Comink.Infrastructure.Ai;
using Xunit;

namespace Comink.Api.IntegrationTests;

public class AiAttachmentProcessorTests
{
    [Fact]
    public void Process_Nhan_PNG_hop_le_thanh_InlineAttachment()
    {
        var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x01 };
        var result = AiAttachmentProcessor.Process(new AiAttachmentInput("screenshot.png", "image/png", pngBytes));

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Value!.InlineAttachment);
        Assert.Equal("image/png", result.Value.InlineAttachment!.MimeType);
        Assert.Null(result.Value.ExtractedText);
    }

    [Fact]
    public void Process_Tu_choi_PNG_gia_mao_magic_bytes()
    {
        var fakePng = "not actually a png"u8.ToArray();
        var result = AiAttachmentProcessor.Process(new AiAttachmentInput("fake.png", "image/png", fakePng));

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.AiAttachmentUnsupported, result.ErrorCode);
    }

    [Fact]
    public void Process_Nhan_PDF_hop_le_thanh_InlineAttachment()
    {
        var pdfBytes = "%PDF-1.4\n%..."u8.ToArray();
        var result = AiAttachmentProcessor.Process(new AiAttachmentInput("notes.pdf", "application/pdf", pdfBytes));

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Value!.InlineAttachment);
        Assert.Equal("application/pdf", result.Value.InlineAttachment!.MimeType);
    }

    [Fact]
    public void Process_Trich_noi_dung_CSV_va_TXT()
    {
        var csv = "MonHoc,Diem\nCTDL,9.5\nCSDL,9.0"u8.ToArray();
        var result = AiAttachmentProcessor.Process(new AiAttachmentInput("scores.csv", "text/csv", csv));

        Assert.True(result.Succeeded);
        Assert.Null(result.Value!.InlineAttachment);
        Assert.Contains("CTDL,9.5", result.Value.ExtractedText);
    }

    [Fact]
    public void Process_Trich_noi_dung_DOCX_trong_bo_nho()
    {
        const string documentXml = """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:body>
                <w:p><w:r><w:t>Đề cương đồ án Comink</w:t></w:r></w:p>
                <w:p><w:r><w:t>Mục tiêu: nhắn tin và gọi nhóm.</w:t></w:r></w:p>
              </w:body>
            </w:document>
            """;

        var docxBytes = CreateZipArchiveBytes(("word/document.xml", documentXml));
        var result = AiAttachmentProcessor.Process(
            new AiAttachmentInput("report.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", docxBytes));

        Assert.True(result.Succeeded);
        Assert.Null(result.Value!.InlineAttachment);
        Assert.Contains("Đề cương đồ án Comink", result.Value.ExtractedText);
        Assert.Contains("nhắn tin và gọi nhóm", result.Value.ExtractedText);
    }

    [Fact]
    public void Process_Trich_noi_dung_XLSX_trong_bo_nho()
    {
        const string sharedStringsXml = """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
              <si><t>Sinh viên</t></si>
              <si><t>Điểm</t></si>
              <si><t>Nguyễn Văn A</t></si>
            </sst>
            """;
        const string sheet1Xml = """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
              <sheetData>
                <row r="1">
                  <c r="A1" t="s"><v>0</v></c>
                  <c r="B1" t="s"><v>1</v></c>
                </row>
                <row r="2">
                  <c r="A2" t="s"><v>2</v></c>
                  <c r="B2"><v>9.5</v></c>
                </row>
              </sheetData>
            </worksheet>
            """;

        var xlsxBytes = CreateZipArchiveBytes(
            ("xl/sharedStrings.xml", sharedStringsXml),
            ("xl/worksheets/sheet1.xml", sheet1Xml));

        var result = AiAttachmentProcessor.Process(
            new AiAttachmentInput("grades.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsxBytes));

        Assert.True(result.Succeeded);
        Assert.Contains("Sinh viên\tĐiểm", result.Value!.ExtractedText);
        Assert.Contains("Nguyễn Văn A\t9.5", result.Value.ExtractedText);
    }

    [Fact]
    public void Process_Tu_choi_tep_vuot_10MB()
    {
        var oversized = new byte[AiRules.MaxAttachmentBytes + 1];
        var result = AiAttachmentProcessor.Process(new AiAttachmentInput("huge.txt", "text/plain", oversized));

        Assert.False(result.Succeeded);
        Assert.Equal(ErrorCodes.AiAttachmentTooLarge, result.ErrorCode);
    }

    [Fact]
    public void Process_Tu_choi_dinh_dang_khong_ho_tro_hoac_nhi_phan()
    {
        var exeResult = AiAttachmentProcessor.Process(new AiAttachmentInput("run.exe", "application/octet-stream", "MZ"u8.ToArray()));
        Assert.False(exeResult.Succeeded);
        Assert.Equal(ErrorCodes.AiAttachmentUnsupported, exeResult.ErrorCode);

        var binaryTxt = AiAttachmentProcessor.Process(new AiAttachmentInput("bin.txt", "text/plain", new byte[] { 65, 0, 66 }));
        Assert.False(binaryTxt.Succeeded);
        Assert.Equal(ErrorCodes.AiAttachmentUnsupported, binaryTxt.ErrorCode);
    }

    private static byte[] CreateZipArchiveBytes(params (string Path, string Content)[] entries)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in entries)
            {
                var entry = archive.CreateEntry(path);
                using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
                writer.Write(content);
            }
        }
        return ms.ToArray();
    }
}
