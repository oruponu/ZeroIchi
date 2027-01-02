using System.Runtime.CompilerServices;
using System.Text;

namespace ZeroIchi.Tests;

internal static class TestCodePages
{
    [ModuleInitializer]
    internal static void Initialize() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
}
