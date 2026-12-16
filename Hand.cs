using System;
using System.Runtime.InteropServices;
using ExileCore2;
using ExileCore2.Shared;
using RectangleF = ExileCore2.Shared.RectangleF;
using Vector2 = System.Numerics.Vector2;

namespace AtlasGuide;

/// <summary>Moves the mouse, clicks and types for one task. Stops if you hold the right mouse button or leave the game. The same file is in EndgameHelper and ExchangeHelper.</summary>
public class Hand(GameController game, Func<int> pauseMs)
{
    private const int LeftDown = 0x02, LeftUp = 0x04, RightDown = 0x08, RightUp = 0x10, Wheel = 0x0800, WheelStep = 120, KeyUp = 0x02;
    private const byte Control = 0xA2, End = 0x23, Backspace = 0x08, Digit0 = 0x30;
    private const int MostDigits = 9;

    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(int flags, int dx, int dy, int data, int extra);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, int flags, int extra);

    private bool _ownRightClick;

    public bool Stopped => (!_ownRightClick && (System.Windows.Forms.Control.MouseButtons & System.Windows.Forms.MouseButtons.Right) != 0) || !game.Window.IsForeground();

    public async SyncTask<bool> Pause(int ms)
    {
        var until = DateTime.Now.AddMilliseconds(ms);
        while (DateTime.Now < until)
        {
            if (Stopped) return false;
            await TaskUtils.NextFrame();
        }
        return !Stopped;
    }

    /// <summary>Waits for something to happen in the game. False when it takes too long or you stopped it.</summary>
    public async SyncTask<bool> Until(Func<bool> happened, int timeoutMs = 2500)
    {
        var giveUp = DateTime.Now.AddMilliseconds(timeoutMs);
        while (DateTime.Now < giveUp)
        {
            if (Stopped) return false;
            if (happened()) return true;
            await TaskUtils.NextFrame();
        }
        return false;
    }

    /// <summary>The press that started the task has to be let go before anything else is clicked.</summary>
    public async SyncTask<bool> WaitForRelease() => await Until(() => System.Windows.Forms.Control.MouseButtons == System.Windows.Forms.MouseButtons.None);

    public void MoveTo(RectangleF target)
    {
        var at = target.Center + game.Window.GetWindowRectangleTimeCache.TopLeft;
        SetCursorPos((int)at.X, (int)at.Y);
    }

    public async SyncTask<bool> Click(RectangleF target, bool holdControl = false)
    {
        MoveTo(target);
        if (!await Pause(pauseMs())) return false;
        if (holdControl)
        {
            keybd_event(Control, 0, 0, 0);
            await Pause(pauseMs());
        }
        mouse_event(LeftDown, 0, 0, 0, 0);
        await Pause(pauseMs() / 2);
        mouse_event(LeftUp, 0, 0, 0, 0);
        await Pause(pauseMs() / 2);
        if (holdControl) keybd_event(Control, 0, KeyUp, 0);
        return await Pause(pauseMs());
    }

    /// <summary>For using an orb.</summary>
    public async SyncTask<bool> RightClick(RectangleF target)
    {
        MoveTo(target);
        if (!await Pause(pauseMs())) return false;
        _ownRightClick = true; // or it would look like the player stopping the task
        mouse_event(RightDown, 0, 0, 0, 0);
        await Pause(pauseMs() / 2);
        mouse_event(RightUp, 0, 0, 0, 0);
        await Pause(pauseMs());
        _ownRightClick = false;
        return !Stopped;
    }

    public async SyncTask<bool> Scroll(bool down)
    {
        mouse_event(Wheel, 0, 0, down ? -WheelStep : WheelStep, 0);
        return await Pause(pauseMs());
    }

    /// <summary>Replaces the number in a box.</summary>
    public async SyncTask<bool> Type(RectangleF box, int number)
    {
        if (!await Click(box)) return false;
        Press(End);
        for (int i = 0; i < MostDigits; i++)
        {
            Press(Backspace);
            await TaskUtils.NextFrame();
        }
        foreach (char digit in number.ToString())
        {
            if (Stopped) return false;
            Press((byte)(Digit0 + digit - '0'));
            await TaskUtils.NextFrame();
        }
        return await Pause(pauseMs());
    }

    private static void Press(byte key)
    {
        keybd_event(key, 0, 0, 0);
        keybd_event(key, 0, KeyUp, 0);
    }
}
