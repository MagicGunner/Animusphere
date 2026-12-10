using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Desktop.Editor.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Animusphere.Desktop.Bootstrap;

internal static class MeshGestureCheck
{
    public static int Run(string output)
    {
        Program.BuildAvaloniaApp().SetupWithoutStarting();
        var canvas = new SectionCanvasControl
        {
            IsMeshEditing = true,
            Mesh = new SectionMesh("gesture", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.Open,
                [new SectionNode(1, -60, 0), new SectionNode(2, 60, 0)],
                [new SectionStrip(1, 1, 2, 2, "steel", "plate", SectionRegionKind.Custom)])
        };
        var window = new Window { Content = canvas, Width = 640, Height = 440, ShowActivated = false };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        using var pointer = new Pointer(1, PointerType.Mouse, true);
        Point center = new(canvas.Bounds.Width / 2, canvas.Bounds.Height / 2);
        Point destination = center + new Vector(56, 30);
        var edits = new List<(int Strip, int Delta)>();
        Point world = default;
        canvas.MeshSubdivisionRequested += (strip, delta) => edits.Add((strip, delta));
        canvas.TelemetryUpdated += (x, z, _) =>
        {
            if (x is double wx && z is double wz) world = new Point(wx, wz);
        };

        Point AtRoot(Point pos) => canvas.TranslatePoint(pos, window)!.Value;
        PointerPointProperties Props(RawInputModifiers buttons, PointerUpdateKind update) => new(buttons, update);
        void Press(Point pos, RawInputModifiers buttons, PointerUpdateKind update) =>
            canvas.RaiseEvent(new PointerPressedEventArgs(canvas, pointer, window, AtRoot(pos), 1, Props(buttons, update), KeyModifiers.None));
        void Move(Point pos, RawInputModifiers buttons = RawInputModifiers.None) =>
            canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, canvas, pointer, window, AtRoot(pos), 2,
                Props(buttons, PointerUpdateKind.Other), KeyModifiers.None));
        void Release(Point pos, PointerUpdateKind update, MouseButton button) =>
            canvas.RaiseEvent(new PointerReleasedEventArgs(canvas, pointer, window, AtRoot(pos), 3,
                Props(RawInputModifiers.None, update), KeyModifiers.None, button));

        Press(center, RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
        Release(center, PointerUpdateKind.LeftButtonReleased, MouseButton.Left);
        Require(edits.SequenceEqual([(1, 1)]), "Left click must increment once.");

        Press(center, RawInputModifiers.RightMouseButton, PointerUpdateKind.RightButtonPressed);
        Require(edits.Count == 1, "Right press must defer the edit.");
        Move((center + new Vector(1, 1)), RawInputModifiers.RightMouseButton);
        Release((center + new Vector(1, 1)), PointerUpdateKind.RightButtonReleased, MouseButton.Right);
        Require(edits.SequenceEqual([(1, 1), (1, -1)]), "Right click with slight movement must decrement once.");
        Move(center);
        Require(world == default, "A click must not change the camera.");

        Press(center, RawInputModifiers.RightMouseButton, PointerUpdateKind.RightButtonPressed);
        pointer.Capture(null);
        Release(center, PointerUpdateKind.RightButtonReleased, MouseButton.Right);
        Require(edits.Count == 2, "Capture loss must cancel a pending decrement.");

        var observations = new List<object>();
        void VerifyPan(string label, MouseButton button, RawInputModifiers buttons, PointerUpdateKind down, PointerUpdateKind up)
        {
            canvas.FitToView();
            Press(center, buttons, down);
            Require(pointer.Captured == canvas, label + " did not capture the pointer.");
            Move(destination, buttons);
            Release(destination, up, button);
            Require(pointer.Captured is null, label + " did not release capture.");
            Move(center);
            Require(world.X < 0 && world.Y > 0, label + " must move both camera axes.");
            Require(edits.Count == 2, label + " must preserve the mesh.");
            observations.Add(new { label, worldX = world.X, worldZ = world.Y, meshEdits = edits.Count });
        }

        VerifyPan("right drag in mesh mode", MouseButton.Right, RawInputModifiers.RightMouseButton,
            PointerUpdateKind.RightButtonPressed, PointerUpdateKind.RightButtonReleased);
        VerifyPan("middle drag in mesh mode", MouseButton.Middle, RawInputModifiers.MiddleMouseButton,
            PointerUpdateKind.MiddleButtonPressed, PointerUpdateKind.MiddleButtonReleased);
        canvas.IsMeshEditing = false;
        VerifyPan("right drag after leaving mesh mode", MouseButton.Right, RawInputModifiers.RightMouseButton,
            PointerUpdateKind.RightButtonPressed, PointerUpdateKind.RightButtonReleased);

        File.WriteAllText(Path.Combine(output, "gestures.json"),
            JsonSerializer.Serialize(new { passed = true, clicks = new[] { 1, -1 }, captureLossCancels = true, observations },
                new JsonSerializerOptions { WriteIndented = true }));
        window.Close();
        return 0;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
