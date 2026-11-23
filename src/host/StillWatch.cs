using System;
using System.Collections.Generic;
using System.Drawing;

// 1.1.12: whether the pet may hold still (the page freezes its animations and ticks once a second: still {on}). Most of
// the app's CPU is the page drawing the moving pet, which nobody sees while:
// - the user is away: no keyboard or mouse input for AwayMs (GetLastInputInfo, this session's input);
// - the pet window is covered: windows above it in the z-order (Presentation.WindowsAbove: the same windows the
//   full-screen check counts) hide all of its rect.
// Checked every CheckMs on the UI thread while the window is shown and the session unlocked (Run); the first input or
// the window coming out from under the others brings it back within CheckMs. Only the drawing stops: the money, the
// reminders and the host's own polls go on as before (a reminder raises a covered pet, which uncovers it).
public class StillWatch : IDisposable
{
    public const int AwayMs = 5 * 60 * 1000;
    const int CheckMs = 1000;
    const int MaxPieces = 64;   // rect pieces Covered keeps track of; more counts as not covered
    readonly Func<uint> idleMs;
    readonly Func<bool> covered;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

    // idleMs: how long since the last input (IdleMs). covered: the window is hidden under others now.
    public StillWatch(Func<uint> idleMs, Func<bool> covered)
    {
        this.idleMs = idleMs;
        this.covered = covered;
        timer.Interval = CheckMs;
        timer.Tick += delegate { Check(); };
    }

    // still flipped (true: hold still).
    public event Action<bool> Changed;

    public bool Still { get; private set; }

    public static bool Away(uint idle)
    {
        return idle >= AwayMs;
    }

    // target is wholly covered by the union of above.
    public static bool Covered(Rectangle target, IEnumerable<Rectangle> above)
    {
        if (target.Width <= 0 || target.Height <= 0 || above == null) return false;
        List<Rectangle> left = new List<Rectangle> { target };
        foreach (Rectangle r in above)
        {
            if (r.Width <= 0 || r.Height <= 0) continue;
            List<Rectangle> next = new List<Rectangle>();
            foreach (Rectangle p in left)
            {
                if (!p.IntersectsWith(r)) { next.Add(p); continue; }
                Rectangle i = Rectangle.Intersect(p, r);
                if (i.Top > p.Top) next.Add(Rectangle.FromLTRB(p.Left, p.Top, p.Right, i.Top));
                if (i.Bottom < p.Bottom) next.Add(Rectangle.FromLTRB(p.Left, i.Bottom, p.Right, p.Bottom));
                if (i.Left > p.Left) next.Add(Rectangle.FromLTRB(p.Left, i.Top, i.Left, i.Bottom));
                if (i.Right < p.Right) next.Add(Rectangle.FromLTRB(i.Right, i.Top, p.Right, i.Bottom));
            }
            if (next.Count == 0) return true;
            if (next.Count > MaxPieces) return false;
            left = next;
        }
        return false;
    }

    // Milliseconds since this session's last keyboard or mouse input (0 when unknown: never away).
    public static uint IdleMs()
    {
        Native.LASTINPUTINFO li = new Native.LASTINPUTINFO();
        li.cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.LASTINPUTINFO));
        if (!Native.GetLastInputInfo(ref li)) return 0;
        return unchecked((uint)Environment.TickCount - li.dwTime);
    }

    // Checks while running (the window shown, the session unlocked); stopped, it stays as it was (the page is paused
    // then anyway) and checks again at once when it runs again.
    public void Run(bool on)
    {
        if (on == timer.Enabled) return;
        if (on) { timer.Start(); Check(); }
        else timer.Stop();
    }

    public void Check()
    {
        bool s;
        try { s = Away(idleMs()) || covered(); }
        catch (Exception) { s = false; }
        if (s == Still) return;
        Still = s;
        Action<bool> h = Changed;
        if (h != null) h(s);
    }

    public void Dispose()
    {
        timer.Stop();
        timer.Dispose();
    }
}
