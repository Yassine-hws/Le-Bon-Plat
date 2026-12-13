using QRCoder;
using Restaurant.Application.Interfaces;

namespace Restaurant.Infrastructure.Services;

public class QrCodeService : IQrCodeService
{
    public byte[] GenererQrCode(string contenu)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(contenu, QRCodeGenerator.ECCLevel.Q);
        var png = new PngByteQRCode(data);
        return png.GetGraphic(20);
    }
}
