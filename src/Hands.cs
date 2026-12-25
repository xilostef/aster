using System.Runtime.InteropServices;

// Notices when the user takes the mouse or the keyboard while a task runs. Aster's own input carries a mark, everything
// else counts as the user. After that the native side refuses Aster's input at once, and the task loop pauses.
static class Hands
{
    const string DLL = "AsterCore.dll";
    public const int Moved = 1, Clicked = 2, Typed = 3, Twice = 4;
    // The hand is often still on the mouse after a click on Send, Approve or Resume.
    const int Grace = 900;
    [DllImport(DLL)]
    static extern int Listen(int on);
    [DllImport(DLL, EntryPoint = "Taken")]
    static extern int TakenNow();
    [DllImport(DLL)]
    internal static extern void Follow(int mode, int grace);
    [DllImport(DLL)]
    internal static extern int Notice(int kind, int code, int x, int y, uint time, int own);
    static bool watching, acting;
    public static int Taken
    {
        get {
            return TakenNow();
        }
    }
    // A task that only looks at the screen leaves mouse and keyboard to the user. Only Esc twice counts there.
    public static bool Begin(bool acts)
    {
        End();
        acting = acts;
        watching = true;
        Watch();
        return Listen(1) == 1;
    }
    public static void Watch()
    {
        if (watching)
            Follow(acting ? 2 : 1, Grace);
    }
    // While a task is paused or waits for an approval, the user needs the mouse.
    public static void Rest()
    {
        if (watching)
            Follow(1, 0);
    }
    public static void End()
    {
        if (!watching)
            return;
        watching = false;
        Listen(0);
        Follow(0, 0);
    }
}
