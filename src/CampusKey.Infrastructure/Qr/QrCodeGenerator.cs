using CampusKey.Application.Abstractions;
using QRCoder;

namespace CampusKey.Infrastructure.Qr;

/// <summary>Server-side QR rendering using the managed QRCoder PNG encoder.</summary>
public sealed class QrCodeGenerator : IQrCodeGenerator
{
    public string GeneratePngDataUrl(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new ArgumentException("QR content cannot be empty.", nameof(content));
        }

        using var generator = new QRCodeGenerator();
        // ECCLevel.M (15% recovery) keeps verification URL QR codes at a lower
        // version with larger, easier-to-scan modules while preserving solid
        // resilience for phone screens, with a full 4-module white quiet zone.
        using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
        // 16 px per module keeps the QR crisp when the mobile card shows it
        // full-screen for a phone camera or webcam scan.
        var png = new PngByteQRCode(data).GetGraphic(16, drawQuietZones: true);
        return $"data:image/png;base64,{Convert.ToBase64String(png)}";
    }
}
