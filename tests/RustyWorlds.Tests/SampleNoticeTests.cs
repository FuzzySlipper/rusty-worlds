using System.Text;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Presentation;

namespace RustyWorlds.Tests;

public sealed class SampleNoticeTests
{
    [Fact]
    public void The_Engine_takes_the_notice_with_its_version_and_greeting()
    {
        UiValueBuilder values = new();
        uint notice = SampleNotice.Write(values);
        string text = Encoding.UTF8.GetString(values.Utf8);
        Assert.Contains(WorldsBuild.Version, text);
        Assert.Contains(Sample.Greeting, text);

        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using UiStream stream = engine.Ui.OpenStream(new UiStreamRequest("test", "test.notice"));
            Assert.True(new UiProjectionPublisher(engine.Ui, stream).Publish(values, notice));
        });
    }

    [Fact]
    public void An_unpacked_build_says_it_is_one() => Assert.Equal("0.1.0-source", WorldsBuild.Version);
}
