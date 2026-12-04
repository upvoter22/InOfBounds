using System;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Game.ClientState.GamePad;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace InOfBounds.Input;

internal enum MouseButton
{
    Left = 0,
    Right = 1,
    Middle = 2,
}

/// <summary>
/// Per-frame snapshot of keyboard, mouse, and gamepad input, plus the context
/// needed to decide whether that input is meant for the 3D world (game window
/// focused, not typing in chat, not interacting with an ImGui window or game UI).
/// </summary>
internal sealed unsafe class InputState
{
    private static readonly int[] MouseVk = { 0x01, 0x02, 0x04 }; // VK_LBUTTON, VK_RBUTTON, VK_MBUTTON

    private readonly IKeyState keys;
    private readonly IGamepadState gamepad;
    private readonly bool[] mouseDown = new bool[3];
    private readonly bool[] mousePrev = new bool[3];
    private nint gameWindow;

    public InputState(IKeyState keys, IGamepadState gamepad)
    {
        this.keys = keys;
        this.gamepad = gamepad;
    }

    /// <summary>The game window is the active foreground window.</summary>
    public bool GameFocused { get; private set; }

    /// <summary>A game text field (chat, search box...) has keyboard focus.</summary>
    public bool GameTextFocused { get; private set; }

    /// <summary>The mouse cursor is over a game UI window (addon).</summary>
    public bool CursorOverGameUi { get; private set; }

    /// <summary>Cursor position in game-window client coordinates.</summary>
    public Vector2 Cursor { get; private set; }

    // Written by the UI each draw so the framework thread can respect ImGui focus.
    public bool ImGuiWantsMouse { get; set; }
    public bool ImGuiWantsKeyboard { get; set; }

    public bool KeyboardAllowed => GameFocused && !GameTextFocused && !ImGuiWantsKeyboard;

    public void Update()
    {
        if (gameWindow == 0)
            gameWindow = Process.GetCurrentProcess().MainWindowHandle;

        var foreground = GetForegroundWindow();
        GetWindowThreadProcessId(foreground, out var pid);
        GameFocused = pid == (uint)Environment.ProcessId;

        if (GetCursorPos(out var pt) && gameWindow != 0 && ScreenToClient(gameWindow, ref pt))
            Cursor = new Vector2(pt.X, pt.Y);

        var stage = AtkStage.Instance();
        GameTextFocused = stage != null && stage->GetFocus() != null;
        CursorOverGameUi = stage != null
            && stage->AtkCollisionManager != null
            && stage->AtkCollisionManager->IntersectingAddon != null;

        for (var i = 0; i < 3; i++)
        {
            mousePrev[i] = mouseDown[i];
            mouseDown[i] = GameFocused && (GetAsyncKeyState(MouseVk[i]) & 0x8000) != 0;
        }
    }

    public bool Key(VirtualKey key) => KeyboardAllowed && keys[key];

    public bool MouseDown(MouseButton button) => mouseDown[(int)button];
    public bool MousePressed(MouseButton button) => mouseDown[(int)button] && !mousePrev[(int)button];
    public bool MouseReleased(MouseButton button) => !mouseDown[(int)button] && mousePrev[(int)button];

    /// <summary>Left stick, normalized to the unit circle, with a dead zone.</summary>
    public Vector2 LeftStick
    {
        get
        {
            var stick = gamepad.LeftStick;
            if (MathF.Abs(stick.X) > 1.5f || MathF.Abs(stick.Y) > 1.5f)
                stick /= 99f; // the game reports sticks in the -99..99 range
            if (stick.Length() < 0.15f)
                return Vector2.Zero;
            return stick.Length() > 1f ? Vector2.Normalize(stick) : stick;
        }
    }

    public bool PadPressed(GamepadButtons button) => gamepad.Pressed(button) > 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ScreenToClient(nint hWnd, ref POINT point);
}
