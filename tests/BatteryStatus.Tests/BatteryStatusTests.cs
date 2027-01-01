using BatteryStatus;
using Xunit;

public class ViewTests
{
    [Theory]
    [InlineData(100, View.Green)]
    [InlineData(50, View.Green)]
    [InlineData(49, View.Orange)]
    [InlineData(20, View.Orange)]
    [InlineData(19, View.Red)]
    [InlineData(0, View.Red)]
    public void Farbe_nach_Ladestand(int p, string color) => Assert.Equal(color, View.ColorFor(p));

    [Fact] public void Getrennt_ist_grau() => Assert.Equal(View.Grey, View.ForDevice("Maus", new Device("Maus", 80, false), "").Bg);
    [Fact] public void Nicht_gefunden_ohne_Farbe() => Assert.Null(View.ForDevice("Maus", null, "").Bg);
    [Fact] public void Anzeigetext_ersetzt_Namen() => Assert.Equal("Headset", View.ForDevice("HyperX", new Device("HyperX", 80, true), "Headset").Label);
    [Fact] public void Prozent() => Assert.Equal("73 %", View.ForDevice("Maus", new Device("Maus", 73, true), "").Value);
}

public class NameTests
{
    [Theory]
    [InlineData("HyperX Cloud Alpha Wireless Hands-Free AG", "HyperX Cloud Alpha Wireless")]
    [InlineData("WH-1000XM4 Stereo", "WH-1000XM4")]
    [InlineData("MX Master 3", "MX Master 3")]
    public void Name_bereinigen(string raw, string clean) => Assert.Equal(clean, Devices.CleanName(raw));

    [Fact]
    public void Umbruch_behaelt_Zeilen()
    {
        var l = KeyImages.Wrap("Maus\nBüro", 19, 2);
        Assert.Equal(["Maus", "Büro"], l);
    }
}
