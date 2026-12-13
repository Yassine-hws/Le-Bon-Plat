namespace Restaurant.Application.Interfaces;

public interface IQrCodeService
{
    byte[] GenererQrCode(string contenu);
}
