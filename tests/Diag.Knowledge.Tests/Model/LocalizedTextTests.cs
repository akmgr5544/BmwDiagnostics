using Diag.Knowledge.Model;

namespace Diag.Knowledge.Tests.Model;

public class LocalizedTextTests
{
    [Fact]
    public void LocalizedText_Get_FallsBackToEnglish()
    {
        var text = new LocalizedText(new Dictionary<string, string> { ["en"] = "Oil", ["de"] = "Öl" });

        Assert.Equal("Öl", text.Get("de"));
        Assert.Equal("Oil", text.Get("fr"));
        Assert.Equal("Oil", LocalizedText.En("Oil").Get("de"));
    }
}
