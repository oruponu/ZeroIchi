using ZeroIchi.Controls;

namespace ZeroIchi.Tests.Controls;

public sealed class ScriptSamplesTests
{
    private readonly List<int> _asked = [];
    private readonly Func<int, string?> _queryOs;

    public ScriptSamplesTests()
    {
        _queryOs = ScriptSamples.AskFirst(codePoint =>
        {
            _asked.Add(codePoint);
            return codePoint == 0x2427 ? null : $"font of {codePoint:X4}";
        });
    }

    [Fact]
    public void AskFirst_FirstCharacterOfAScript_AsksForTheSampleBefore()
    {
        Assert.Null(_queryOs(0x2427));

        Assert.Equal(['!', 0x2427], _asked);
    }

    [Fact]
    public void AskFirst_LaterCharactersOfTheScript_AreAskedAlone()
    {
        _queryOs(0x2427);

        Assert.Equal("font of 2705", _queryOs(0x2705));
        Assert.Equal(['!', 0x2427, 0x2705], _asked);
    }

    [Fact]
    public void AskFirst_AnotherScript_HasItsOwnSample()
    {
        _queryOs(0x2427);
        _queryOs(0x061E);

        Assert.Equal(['!', 0x2427, 0x0627, 0x061E], _asked);
    }

    [Fact]
    public void AskFirst_TheSampleItself_IsAskedOnce()
    {
        Assert.Equal("font of 0627", _queryOs(0x0627));

        Assert.Equal([0x0627], _asked);
    }
}
