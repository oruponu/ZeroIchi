using System.Text;
using ZeroIchi.Models.FileStructure.Ksy;
using ZeroIchi.Models.FileStructure.Ksy.Model;
using static ZeroIchi.Tests.Formats.BuiltinFormat;
using static ZeroIchi.Tests.Ksy.Runtime.KsyTestRunner;

namespace ZeroIchi.Tests.Formats;

public sealed class BuiltinHeadingTests
{
    private static byte[] Riff(string type, string id, byte[] data)
    {
        byte[] body = [.. Encoding.ASCII.GetBytes(type + id), (byte)data.Length, 0, 0, 0, .. data, .. new byte[data.Length % 2]];
        return [.. "RIFF"u8, (byte)body.Length, 0, 0, 0, .. body];
    }

    [Fact]
    public void Wav_NamesTheChunks()
    {
        var root = Parse("media/wav", Riff("WAVE", "fmt ", [1, 0, 1, 0, 0x40, 0x1F, 0, 0, 0x40, 0x1F, 0, 0, 1, 0, 8, 0]));

        AssertHeadings(Node(root, "chunks"), ("fmt", ""));
    }

    [Fact]
    public void Webp_NamesTheChunks()
    {
        var root = Parse("image/webp", Riff("WEBP", "VP8L", [0x2F, 0, 0, 0, 0]));

        AssertHeadings(Node(root, "payload/chunks"), ("VP8L", ""));
    }

    [Fact]
    public void Png_NamesTheChunks()
    {
        var root = Parse("image/png",
        [
            0x89, .. "PNG\r\n"u8, 0x1A, 0x0A,
            0, 0, 0, 13, .. "IHDR"u8, 0, 0, 0, 2, 0, 0, 0, 3, 8, 2, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, .. "IEND"u8, 0, 0, 0, 0,
        ]);

        AssertHeadings(Node(root, "chunks"), ("IEND", ""));
    }

    [Fact]
    public void Gif_NamesTheBlocks()
    {
        var root = Parse("image/gif", [.. "GIF89a"u8, 1, 0, 1, 0, 0, 0, 0, 0x3B]);

        AssertHeadings(Node(root, "blocks"), ("end_of_file", ""));
    }

    [Fact]
    public void Ttf_NamesTheTables()
    {
        var font = Path.Combine(RepositoryRoot.FullName, "src", "ZeroIchi", "Assets", "Fonts", "RobotoMono-Regular.ttf");

        var root = Parse("font/ttf", File.ReadAllBytes(font));

        Assert.True(Node(root, "directory_table").IsHeadingList);
        var table = Node(root, "directory_table/directory_table[0]");
        Assert.Equal("GSUB", table.Heading);
        Assert.StartsWith("[680b]:", table.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Pe_NamesTheSections()
    {
        var root = Parse("executable/microsoft_pe", File.ReadAllBytes(typeof(object).Assembly.Location));

        Assert.True(Node(root, "pe/sections").IsHeadingList);
        Assert.Equal(".text", Node(root, "pe/sections/sections[0]").Heading);
    }

    [Fact]
    public void Exif_NamesTheFieldsByTheTagOfTheirDirectory()
    {
        var root = Parse("image/exif",
        [
            .. "II"u8, 42, 0, 8, 0, 0, 0,
            2, 0,
            0x0F, 0x01, 2, 0, 4, 0, 0, 0, .. "abc\0"u8,
            0x25, 0x88, 4, 0, 1, 0, 0, 0, 38, 0, 0, 0,
            0, 0, 0, 0,
            1, 0,
            1, 0, 2, 0, 2, 0, 0, 0, .. "N\0\0\0"u8,
            0, 0, 0, 0,
        ]);

        Assert.Equal("", Errors(root));
        AssertHeadings(Node(root, "body/ifd0/fields"), ("make", ""), ("gps_info", ""));
        AssertHeadings(Node(root, "body/ifd0/fields/fields[1]/sub_ifd/fields"), ("gps_latitude_ref", ""));
    }

    [Fact]
    public void Elf_HasTwoListsWithHeadingsInTheHeader()
    {
        var elf = KsyModelBuilder.Load("executable/elf", KsyBuiltinFormats.CreateSource(), KsyBuiltinFormats.CreateNativeTypes())
            .Format!.Root;

        var header = elf.Types["endian_elf"];
        Assert.Contains(header.Instances, i => i.Id == "program_headers");
        Assert.Contains(header.Instances, i => i.Id == "section_headers");
        Assert.Null(header.HeadingList);
    }
}
