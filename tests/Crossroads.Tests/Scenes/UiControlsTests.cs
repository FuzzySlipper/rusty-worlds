using System.Text;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using RustyWorlds.Developing;

namespace Crossroads.Tests.Scenes;

/// <summary>The Crossroads shared page controls showcase toggle, intent close, and Escape behaviour.</summary>
public sealed class UiControlsTests
{
    [Fact]
    public void Controls_showcase_toggles_via_debug_command_and_closes_via_intent_or_Back() => Loaded.InTheWindow("street", (product, window) =>
    {
        window.Update(2);
        Assert.False(product.UiControls.IsOpen);
        Assert.Contains("controlsPage", product.Sent);

        Assert.True(product.UiControls.Controls("on").Succeeded);
        Assert.True(product.UiControls.IsOpen);
        window.Update(1);
        Assert.Contains("controlsPage", product.Sent);

        // Invalid argument leaves state unchanged and fails clearly.
        Assert.False(product.UiControls.Controls("maybe").Succeeded);
        Assert.True(product.UiControls.IsOpen);

        // Closing from the page via crossroads.controls intent closes cleanly.
        window.Send(new ProductInputEvent
        {
            Kind = InputEventKind.DirectProductPayload,
            ValueKind = InputValueKind.ProductPayload,
            Intent = Encoding.UTF8.GetBytes("crossroads.controls"),
            PayloadContract = Encoding.UTF8.GetBytes("crossroads.controls.v1"),
            PayloadData = Encoding.UTF8.GetBytes("""{"open":false}"""),
        });
        Assert.False(product.UiControls.IsOpen);

        // Opening again and pressing Escape steps back and closes the showcase.
        Assert.True(product.UiControls.Controls("on").Succeeded);
        window.Update(1);
        Assert.True(product.UiControls.IsOpen);
        window.Tap(KeyboardControl.Escape);
        Assert.False(product.UiControls.IsOpen);
        Assert.False(product.Back());
    });

    [Fact]
    public void Developer_menu_exposes_controls_showcase_switch() => Loaded.InTheWindow("street", (product, window) =>
    {
        Registrar registrar = new();
        product.RegisterDebugCommands(registrar);
        MenuDebugModule menu = registrar.All.OfType<MenuDebugModule>().Single();
        window.Update(2);

        Assert.Contains("controls:", menu.List().Message);
        JsonNode data = JsonNode.Parse(menu.Data("controls").Message)!;
        JsonNode toggle = data["lines"]!.AsArray().Single(line => (string)line!["kind"]! == "switch")!;
        Assert.Equal((false, "ui.controls on", "ui.controls off"), ((bool)toggle["isOn"]!, (string)toggle["on"]!, (string)toggle["off"]!));
    });

    private sealed class Registrar : IDebugCommandModuleRegistrar
    {
        internal List<IDebugCommandModule> All { get; } = [];
        public DebugCommandRegistrationResult Register<TModule>(TModule module) where TModule : class, IDebugCommandModule
        {
            All.Add(module);
            return default;
        }
    }
}
