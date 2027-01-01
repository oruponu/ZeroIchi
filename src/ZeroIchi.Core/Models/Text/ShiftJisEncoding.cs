using System.Text;

namespace ZeroIchi.Models.Text;

internal static class ShiftJisEncoding
{
    public static Encoding Instance { get; } = Create();

    private static Encoding Create()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        // Only the default decoder fallback reads duplicate pairs such as EE E0, which is the same character as FB FC
        return Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, Encoding.GetEncoding(932).DecoderFallback);
    }
}
