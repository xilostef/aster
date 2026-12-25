#define UNICODE
#define _UNICODE
#include <algorithm>
#include <atomic>
#include <cwctype>
#include <map>
#include <string>
#include <vector>
#include <windows.h>
#include <mmsystem.h>
using namespace std;
#define API extern "C" __declspec(dllexport)
static atomic<bool> stopped{true};
static atomic<unsigned> generation{0};
API void Arm()
{
    ++generation;
    stopped = false;
}
API void Halt()
{
    stopped = true;
}
// Every input that Aster sends carries this mark. Input without it comes from the user, or from a program that acts for the
// user, such as remote control.
static const ULONG_PTR ours = 0x41535452;
// 0 off, 1 only Esc twice, 2 everything. And what was noticed: 1 mouse moved, 2 clicked or scrolled, 3 typed, 4 Esc twice.
static atomic<int> following{0}, taken{0};
static bool cancelled()
{
    return stopped || taken || (GetAsyncKeyState(VK_F8) & 0x8000);
}
static SRWLOCK trailGate = SRWLOCK_INIT;
static struct
{
    bool known, held, escaped;
    int x, y, dx, dy;
    DWORD at, escape, calm;
} trail;
// Starts, changes or ends the watching. Movement is ignored for "grace" ms, because a hand is often still on the mouse
// after a click on Send or Approve. Esc twice survives a change from 2 to 1, so that the first Esc can pause the task.
API void Follow(int mode, int grace)
{
    AcquireSRWLockExclusive(&trailGate);
    trail.known = false;
    trail.dx = trail.dy = 0;
    trail.calm = GetTickCount() + grace;
    if (!mode || !following)
        trail.escaped = trail.held = false;
    if (!mode || !following || taken != 4)
        taken = 0;
    following = mode;
    ReleaseSRWLockExclusive(&trailGate);
}
API int Taken()
{
    return taken;
}
// Decides about one input. Kinds: 0 movement, 1 button or wheel, 2 key pressed, 3 key released. Nothing is stored except
// the last pointer position and the time of the last Esc.
API int Notice(int kind, int code, int x, int y, unsigned time, int own)
{
    AcquireSRWLockExclusive(&trailGate);
    int seen = 0;
    if (kind == 0)
    {
        if (trail.known && !own && int(time - trail.calm) >= 0)
        {
            // A bump or a drifting mouse moves a few pixels now and then. A hand moves on.
            if (time - trail.at > 400)
                trail.dx = trail.dy = 0;
            trail.dx += x - trail.x;
            trail.dy += y - trail.y;
            trail.at = time;
            if (trail.dx * trail.dx + trail.dy * trail.dy > 12 * 12)
                seen = 1;
        }
        trail.known = true;
        trail.x = x;
        trail.y = y;
    }
    else if (!own && kind == 1)
        seen = 2;
    else if (!own && kind == 3 && code == VK_ESCAPE)
        trail.held = false;
    else if (!own && kind == 2 && code == VK_ESCAPE)
    {
        // A key that is held down repeats. That is one press.
        if (!trail.held)
        {
            seen = trail.escaped && time - trail.escape <= 600 ? 4 : 3;
            trail.escaped = true;
            trail.escape = time;
        }
        trail.held = true;
    }
    else if (!own && kind == 2)
    {
        trail.escaped = false;
        // Aster's own keys, Print Screen, and browser, volume and media keys take nothing over.
        if (code != VK_F8 && code != VK_F9 && code != VK_SNAPSHOT && !(code >= VK_BROWSER_BACK && code <= VK_LAUNCH_APP2))
            seen = 3;
    }
    if (following && (seen == 4 || (seen && following == 2 && !taken)))
        taken = seen;
    ReleaseSRWLockExclusive(&trailGate);
    return taken;
}
static LRESULT CALLBACK onMouse(int code, WPARAM w, LPARAM l)
{
    if (code == HC_ACTION)
    {
        auto e = (const MSLLHOOKSTRUCT *)l;
        bool own = e->dwExtraInfo == ours;
        if (w == WM_MOUSEMOVE)
            Notice(0, 0, e->pt.x, e->pt.y, e->time, own);
        else if (w == WM_LBUTTONDOWN || w == WM_RBUTTONDOWN || w == WM_MBUTTONDOWN || w == WM_XBUTTONDOWN || w == WM_MOUSEWHEEL || w == WM_MOUSEHWHEEL)
            Notice(1, 0, 0, 0, e->time, own);
    }
    return CallNextHookEx(nullptr, code, w, l);
}
static LRESULT CALLBACK onKey(int code, WPARAM w, LPARAM l)
{
    if (code == HC_ACTION)
    {
        auto e = (const KBDLLHOOKSTRUCT *)l;
        Notice(w == WM_KEYDOWN || w == WM_SYSKEYDOWN ? 2 : 3, e->vkCode, 0, 0, e->time, e->dwExtraInfo == ours);
    }
    return CallNextHookEx(nullptr, code, w, l);
}
static HANDLE listener, listening;
static DWORD listenerId;
static atomic<bool> hooked{false};
// Windows waits for this thread on every movement of the mouse, so it does nothing else.
static DWORD WINAPI watchInput(void *)
{
    MSG m;
    PeekMessageW(&m, nullptr, WM_USER, WM_USER, PM_NOREMOVE);
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_HIGHEST);
    HMODULE self = nullptr;
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCWSTR)&watchInput, &self);
    HHOOK a = SetWindowsHookExW(WH_MOUSE_LL, onMouse, self, 0), b = SetWindowsHookExW(WH_KEYBOARD_LL, onKey, self, 0);
    hooked = a && b;
    SetEvent(listening);
    while (GetMessageW(&m, nullptr, 0, 0) > 0)
        ;
    if (a)
        UnhookWindowsHookEx(a);
    if (b)
        UnhookWindowsHookEx(b);
    hooked = false;
    return 0;
}
// Called by one thread only.
API int Listen(int on)
{
    if (on && !listener)
    {
        if (!listening)
            listening = CreateEventW(nullptr, FALSE, FALSE, nullptr);
        listener = CreateThread(nullptr, 0, watchInput, nullptr, 0, &listenerId);
        if (listener)
            WaitForSingleObject(listening, 1000);
    }
    else if (!on && listener)
    {
        PostThreadMessageW(listenerId, WM_QUIT, 0, 0);
        WaitForSingleObject(listener, 1000);
        CloseHandle(listener);
        listener = nullptr;
    }
    return hooked;
}
static wstring normalize(wstring v)
{
    transform(v.begin(), v.end(), v.begin(), [](wchar_t c) { return towlower(c); });
    while (!v.empty() && wcschr(L".!? ", v.back()))
        v.pop_back();
    if (v.find(L"please ") == 0)
        v.erase(0, 7);
    return v;
}
static const map<wstring, wstring> apps = {{L"notepad", L"notepad.exe"},
                                           {L"calculator", L"calc.exe"},
                                           {L"paint", L"mspaint.exe"},
                                           {L"file explorer", L"explorer.exe"}};
static const map<wstring, pair<int, int>> keys = {{L"enter", {0, VK_RETURN}},
                                                  {L"escape", {0, VK_ESCAPE}},
                                                  {L"tab", {0, VK_TAB}},
                                                  {L"shift tab", {VK_SHIFT, VK_TAB}},
                                                  {L"backspace", {0, VK_BACK}},
                                                  {L"down", {0, VK_DOWN}},
                                                  {L"up", {0, VK_UP}},
                                                  {L"left", {0, VK_LEFT}},
                                                  {L"right", {0, VK_RIGHT}},
                                                  {L"home", {0, VK_HOME}},
                                                  {L"end", {0, VK_END}},
                                                  {L"space", {0, VK_SPACE}},
                                                  {L"address bar", {VK_CONTROL, 'L'}},
                                                  {L"find", {VK_CONTROL, 'F'}},
                                                  {L"select all", {VK_CONTROL, 'A'}},
                                                  {L"new tab", {VK_CONTROL, 'T'}},
                                                  {L"undo", {VK_CONTROL, 'Z'}},
                                                  {L"save", {VK_CONTROL, 'S'}},
                                                  {L"back", {VK_MENU, VK_LEFT}}};
// Shortcut chords: "ctrl+shift+esc", "win", "alt+tab", "f5", "ctrl+l", plus the legacy names above.
static bool chord(wstring v, vector<WORD> &mods, WORD &base)
{
    mods.clear();
    base = 0;
    auto legacy = keys.find(v);
    if (legacy != keys.end())
    {
        if (legacy->second.first)
            mods.push_back((WORD)legacy->second.first);
        base = (WORD)legacy->second.second;
        return true;
    }
    static const map<wstring, WORD> named = {
        {L"enter", VK_RETURN}, {L"return", VK_RETURN}, {L"esc", VK_ESCAPE}, {L"escape", VK_ESCAPE},
        {L"tab", VK_TAB}, {L"backspace", VK_BACK}, {L"delete", VK_DELETE}, {L"del", VK_DELETE},
        {L"insert", VK_INSERT}, {L"home", VK_HOME}, {L"end", VK_END}, {L"pageup", VK_PRIOR},
        {L"page up", VK_PRIOR}, {L"pgup", VK_PRIOR}, {L"pagedown", VK_NEXT}, {L"page down", VK_NEXT},
        {L"pgdn", VK_NEXT}, {L"up", VK_UP}, {L"down", VK_DOWN}, {L"left", VK_LEFT}, {L"right", VK_RIGHT},
        {L"space", VK_SPACE}, {L"win", VK_LWIN}, {L"windows", VK_LWIN}, {L"start", VK_LWIN},
        {L"menu", VK_APPS}, {L"apps", VK_APPS}, {L"plus", VK_OEM_PLUS}, {L"minus", VK_OEM_MINUS},
        {L"comma", VK_OEM_COMMA}, {L"period", VK_OEM_PERIOD}};
    static const map<wstring, WORD> modifiers = {{L"ctrl", VK_CONTROL}, {L"control", VK_CONTROL},
                                                 {L"shift", VK_SHIFT}, {L"alt", VK_MENU},
                                                 {L"win", VK_LWIN}, {L"windows", VK_LWIN}};
    vector<wstring> parts;
    size_t from = 0;
    for (size_t i = 0; i <= v.size(); i++)
        if (i == v.size() || v[i] == L'+')
        {
            auto t = v.substr(from, i - from);
            while (!t.empty() && t.front() == L' ')
                t.erase(0, 1);
            while (!t.empty() && t.back() == L' ')
                t.pop_back();
            if (t.empty())
                return false;
            parts.push_back(t);
            from = i + 1;
        }
    if (parts.empty() || parts.size() > 4)
        return false;
    for (size_t i = 0; i + 1 < parts.size(); i++)
    {
        auto m = modifiers.find(parts[i]);
        if (m == modifiers.end() || find(mods.begin(), mods.end(), m->second) != mods.end())
            return false;
        mods.push_back(m->second);
    }
    auto &last = parts.back();
    auto n = named.find(last);
    if (n != named.end())
        base = n->second;
    else if (last.size() == 1 && iswalnum(last[0]) && last[0] < 128)
    {
        // Bare letters and digits belong to type, not key.
        if (mods.empty())
            return false;
        base = (WORD)towupper(last[0]);
    }
    else if (last.size() >= 2 && last.size() <= 3 && last[0] == L'f' && iswdigit(last[1]))
    {
        int f = _wtoi(last.c_str() + 1);
        if (f < 1 || f > 24)
            return false;
        base = (WORD)(VK_F1 + f - 1);
    }
    else
        return false;
    bool win = find(mods.begin(), mods.end(), (WORD)VK_LWIN) != mods.end();
    bool ctrl = find(mods.begin(), mods.end(), (WORD)VK_CONTROL) != mods.end();
    bool alt = find(mods.begin(), mods.end(), (WORD)VK_MENU) != mods.end();
    // Locking the PC or the secure attention sequence would take the desktop away from the user.
    if ((win && base == 'L') || (ctrl && alt && base == VK_DELETE))
        return false;
    return true;
}
static bool appName(const wstring &v)
{
    return !v.empty() && v.size() <= 80 && none_of(v.begin(), v.end(), [](wchar_t c) { return c < 32 || c == 127; });
}
API const wchar_t *Local(const wchar_t *raw)
{
    static thread_local wstring result;
    wstring s = normalize(raw);
    result = L"";
    // Any "open X": the app launcher decides whether X is an installed app, else the task goes to the model.
    for (auto p : {L"open ", L"start ", L"launch ", L"run "})
        if (s.find(p) == 0 && appName(s.substr(wcslen(p))) && s.find(L"http") == wstring::npos)
            result = L"open|" + s.substr(wcslen(p));
    if (s == L"scroll down" || s == L"scroll up")
        result = L"scroll|" + s.substr(7);
    vector<WORD> m;
    WORD b;
    if (s.find(L"press ") == 0 && chord(s.substr(6), m, b))
        result = L"key|" + s.substr(6);
    if (s.find(L"type ") == 0)
        result = L"type|" + wstring(raw).substr(wstring(raw).find(L' ') == 6 ? 12 : 5);
    if (s == L"click here")
        result = L"here|";
    if (s == L"what time is it" || s == L"tell me the time")
        result = L"time|";
    if (s == L"stop" || s == L"cancel")
        result = L"stop|";
    return result.c_str();
}
API int Valid(const wchar_t *op, const wchar_t *arg, int x, int y)
{
    wstring k(op), v(arg);
    if (k == L"open")
        return appName(v);
    if (k == L"key")
    {
        vector<WORD> m;
        WORD b;
        return chord(v, m, b);
    }
    if (k == L"type")
        return !v.empty() && v.size() <= 2000 && none_of(v.begin(), v.end(), [](wchar_t c) {
            return (c < 32 && c != L'\n') || c == 127 || (c >= 0x202a && c <= 0x202e) || (c >= 0x2066 && c <= 0x2069);
        });
    if (k == L"scroll" && v != L"up" && v != L"down")
        return false;
    return (k == L"scroll" || ((k == L"click" || k == L"double" || k == L"right" || k == L"move") && v.empty())) &&
           x >= 0 && x < GetSystemMetrics(0) && y >= 0 && y < GetSystemMetrics(1);
}
static INPUT key(WORD vk, WORD ch = 0, bool release = false)
{
    INPUT i{};
    i.type = INPUT_KEYBOARD;
    i.ki.wVk = vk;
    i.ki.wScan = ch;
    i.ki.dwFlags = (ch ? KEYEVENTF_UNICODE : 0) | (release ? KEYEVENTF_KEYUP : 0);
    i.ki.dwExtraInfo = ours;
    return i;
}
static INPUT mouse(DWORD flags, int delta = 0)
{
    INPUT i{};
    i.type = INPUT_MOUSE;
    i.mi.dwFlags = flags;
    i.mi.mouseData = delta;
    i.mi.dwExtraInfo = ours;
    return i;
}
static bool sendBatch(INPUT *events, UINT n)
{
    UINT sent = SendInput(n, events, sizeof(INPUT));
    if (sent == n)
        return true;
    for (UINT j = sent; j < n; j++)
    {
        auto &e = events[j];
        if (e.type == INPUT_KEYBOARD ? (e.ki.dwFlags & KEYEVENTF_KEYUP)
                                     : (e.mi.dwFlags & (MOUSEEVENTF_LEFTUP | MOUSEEVENTF_RIGHTUP)))
            SendInput(1, &e, sizeof e);
    }
    return false;
}
static bool ready(HWND target)
{
    if (cancelled() || !target || GetForegroundWindow() != target)
        return false;
    for (int vk : {VK_MENU, VK_CONTROL, VK_SHIFT, VK_LWIN, VK_RWIN, VK_LBUTTON, VK_RBUTTON})
        if (GetAsyncKeyState(vk) & 0x8000)
            return false;
    return true;
}
// Everything on the clipboard that can be copied. Bitmaps and palettes are rebuilt by Windows from the DIB.
typedef vector<pair<UINT, vector<BYTE>>> Clip;
static bool openClipboard(HWND owner)
{
    for (int i = 0; i < 20; i++)
    {
        if (OpenClipboard(owner))
            return true;
        Sleep(10);
    }
    return false;
}
static bool keepClipboard(Clip &saved)
{
    bool any = false;
    for (UINT f = EnumClipboardFormats(0); f; f = EnumClipboardFormats(f))
    {
        any = true;
        if (f == CF_BITMAP || f == CF_PALETTE || f == CF_METAFILEPICT || f == CF_ENHMETAFILE || f == CF_OWNERDISPLAY ||
            (f >= CF_DSPTEXT && f <= CF_DSPENHMETAFILE) || (f >= CF_PRIVATEFIRST && f <= CF_GDIOBJLAST))
            continue;
        HANDLE h = GetClipboardData(f);
        void *p = h ? GlobalLock(h) : nullptr;
        if (!p)
            continue;
        auto b = static_cast<BYTE *>(p);
        saved.push_back({f, vector<BYTE>(b, b + GlobalSize(h))});
        GlobalUnlock(h);
    }
    return !any || !saved.empty();
}
static bool putClipboard(UINT format, const void *data, size_t size)
{
    HGLOBAL h = GlobalAlloc(GMEM_MOVEABLE, max<size_t>(size, 1));
    if (!h)
        return false;
    memcpy(GlobalLock(h), data, size);
    GlobalUnlock(h);
    if (SetClipboardData(format, h))
        return true;
    GlobalFree(h);
    return false;
}
// Pastes text in one go and puts the previous clipboard back. Returns 1 when pasted, 0 when input was refused and
// -1 when the clipboard could not be used, so the caller types instead.
static int paste(const wstring &text, HWND target, unsigned epoch)
{
    HWND owner = CreateWindowExW(0, L"STATIC", L"", 0, 0, 0, 0, 0, HWND_MESSAGE, nullptr, nullptr, nullptr);
    if (!owner)
        return -1;
    Clip saved;
    int result = -1;
    if (openClipboard(owner))
    {
        if (keepClipboard(saved) && EmptyClipboard())
        {
            wstring lines;
            for (auto c : text)
                lines += c == L'\n' ? wstring(L"\r\n") : wstring(1, c);
            bool put = putClipboard(CF_UNICODETEXT, lines.c_str(), (lines.size() + 1) * 2);
            // Keeps this short stop out of the clipboard history and cloud clipboard.
            DWORD no = 0;
            putClipboard(RegisterClipboardFormatW(L"ExcludeClipboardContentFromMonitorProcessing"), &no, 4);
            putClipboard(RegisterClipboardFormatW(L"CanIncludeInClipboardHistory"), &no, 4);
            putClipboard(RegisterClipboardFormatW(L"CanUploadToCloudClipboard"), &no, 4);
            CloseClipboard();
            DWORD mark = GetClipboardSequenceNumber();
            if (put)
            {
                INPUT v[] = {key(VK_CONTROL), key('V'), key('V', 0, true), key(VK_CONTROL, 0, true)};
                result = generation == epoch && ready(target) && sendBatch(v, 4) ? 1 : 0;
                // Apps read the clipboard a moment after the shortcut.
                if (result)
                    Sleep(500);
            }
            // Something copied in the meantime is newer than what was saved.
            if (GetClipboardSequenceNumber() == mark && openClipboard(owner))
            {
                EmptyClipboard();
                for (auto &f : saved)
                    putClipboard(f.first, f.second.data(), f.second.size());
                CloseClipboard();
            }
        }
        else
            CloseClipboard();
    }
    DestroyWindow(owner);
    return result;
}
// Moves the pointer with Aster's mark.
static bool glide(int x, int y)
{
    INPUT i = mouse(MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE);
    int w = GetSystemMetrics(SM_CXSCREEN), h = GetSystemMetrics(SM_CYSCREEN);
    i.mi.dx = (int)((x * 65536LL + 32768) / w);
    i.mi.dy = (int)((y * 65536LL + 32768) / h);
    return SendInput(1, &i, sizeof i) == 1;
}
static bool isTerminal(HWND h)
{
    wchar_t name[80] = {};
    GetClassNameW(h, name, 80);
    return !wcscmp(name, L"ConsoleWindowClass") || !wcscmp(name, L"CASCADIA_HOSTING_WINDOW_CLASS") || !wcscmp(name, L"mintty");
}
API int Perform(const wchar_t *op, const wchar_t *arg, int x, int y, HWND target)
{
    auto epoch = generation.load();
    if (!Valid(op, arg, x, y) || cancelled())
        return 0;
    wstring k(op), v(arg);
    if (k == L"open")
    {
        if (!apps.count(v))
            return 0;
        wchar_t base[MAX_PATH] = {};
        if (k == L"open" && v == L"file explorer")
            GetWindowsDirectoryW(base, MAX_PATH);
        else
            GetSystemDirectoryW(base, MAX_PATH);
        auto path = wstring(base) + L"\\" + apps.at(v);
        STARTUPINFOW si{};
        si.cb = sizeof si;
        PROCESS_INFORMATION pi{};
        if (cancelled() ||
            !CreateProcessW(path.c_str(), nullptr, nullptr, nullptr, FALSE, 0, nullptr, nullptr, &si, &pi))
            return 0;
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        return 1;
    }
    if (!ready(target))
        return 0;
    if (k == L"type")
    {
        // Some apps, such as the Windows 11 Notepad, read typed letters late and mix them up when they arrive quickly.
        // Longer text is therefore pasted, and short text is typed at a pace those apps can follow.
        if ((v.size() > 24 || v.find(L'\n') != wstring::npos) && !isTerminal(target))
        {
            int pasted = paste(v, target, epoch);
            if (pasted >= 0)
                return pasted;
        }
        for (auto c : v)
        {
            if (generation != epoch || !ready(target))
                return 0;
            if (c == L'\n')
            {
                // Shift+Enter starts a new line everywhere and never sends a chat message or submits a form.
                INPUT line[] = {key(VK_SHIFT), key(VK_RETURN), key(VK_RETURN, 0, true), key(VK_SHIFT, 0, true)};
                if (!sendBatch(line, 4))
                    return 0;
                for (int i = 0; i < 20 && (GetAsyncKeyState(VK_SHIFT) & 0x8000); i++)
                    Sleep(5);
                Sleep(20);
                continue;
            }
            INPUT pair[] = {key(0, c), key(0, c, true)};
            if (!sendBatch(pair, 2))
                return 0;
            Sleep(20);
        }
    }
    else if (k == L"key")
    {
        vector<WORD> mods;
        WORD b;
        chord(v, mods, b);
        vector<INPUT> events;
        for (auto m : mods)
            events.push_back(key(m));
        events.push_back(key(b));
        events.push_back(key(b, 0, true));
        for (auto m = mods.rbegin(); m != mods.rend(); ++m)
            events.push_back(key(*m, 0, true));
        return sendBatch(events.data(), (UINT)events.size());
    }
    else
    {
        if (!glide(x, y))
            return 0;
        if (k == L"move")
            return 1;
        Sleep(60);
        POINT p{};
        // Windows may round the position by a pixel.
        if (GetCursorPos(&p) && (p.x != x || p.y != y) && abs(p.x - x) <= 2 && abs(p.y - y) <= 2)
            SetCursorPos(x, y);
        if (generation != epoch || !ready(target) || !GetCursorPos(&p) || p.x != x || p.y != y)
            return 0;
        if (k == L"scroll")
        {
            INPUT wheel = mouse(MOUSEEVENTF_WHEEL, v == L"up" ? 360 : -360);
            return sendBatch(&wheel, 1);
        }
        bool r = k == L"right";
        auto down = mouse(r ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_LEFTDOWN);
        auto up = mouse(r ? MOUSEEVENTF_RIGHTUP : MOUSEEVENTF_LEFTUP);
        INPUT clicks[] = {down, up, down, up};
        return sendBatch(clicks, k == L"double" ? 4 : 2);
    }
    return 1;
}

// Presses the left button at the first point, follows the path and releases at the last one. The button is always
// released, also when F8, a focus change or the user's own mouse movement ends the stroke early.
API int Stroke(const int *xy, int count, int hold, HWND target)
{
    auto epoch = generation.load();
    if (!xy || count < 2 || count > 2000 || !ready(target))
        return 0;
    int w = GetSystemMetrics(SM_CXSCREEN), h = GetSystemMetrics(SM_CYSCREEN);
    for (int i = 0; i < count; i++)
        if (xy[2 * i] < 0 || xy[2 * i] >= w || xy[2 * i + 1] < 0 || xy[2 * i + 1] >= h)
            return 0;
    timeBeginPeriod(1);
    int ok = 0;
    bool down = false;
    if (glide(xy[0], xy[1]))
    {
        Sleep(25);
        INPUT press = mouse(MOUSEEVENTF_LEFTDOWN);
        if (generation == epoch && ready(target) && SendInput(1, &press, sizeof press) == 1)
        {
            ok = 1;
            down = true;
            Sleep(max(15, min(hold, 1000)));
            for (int i = 1; i < count && ok; i++)
            {
                int ax = xy[2 * i - 2], ay = xy[2 * i - 1], bx = xy[2 * i], by = xy[2 * i + 1];
                int steps = max(1, max(abs(bx - ax), abs(by - ay)) / 10);
                for (int k = 1; k <= steps && ok; k++)
                {
                    int x = ax + (bx - ax) * k / steps, y = ay + (by - ay) * k / steps;
                    POINT p{};
                    if (generation != epoch || cancelled() || GetForegroundWindow() != target || !glide(x, y))
                        ok = 0;
                    Sleep(2);
                    if (ok && GetCursorPos(&p) && (abs(p.x - x) > 60 || abs(p.y - y) > 60))
                        ok = 0;
                }
            }
            Sleep(max(15, min(hold, 1000)));
        }
    }
    if (down)
    {
        INPUT up = mouse(MOUSEEVENTF_LEFTUP);
        SendInput(1, &up, sizeof up);
        for (int i = 0; i < 20 && (GetAsyncKeyState(VK_LBUTTON) & 0x8000); i++)
            Sleep(5);
        Sleep(20);
    }
    timeEndPeriod(1);
    return ok;
}

// Scan locked 24-bit BGR frames directly. The safety checks sample at the same
// locations as the original GetPixel loop, including a denser pointer region.
API int SameFrame(const BYTE *a, int strideA, const BYTE *b, int strideB, int width, int height, int px, int py)
{
    auto different = [&](int x, int y) {
        auto left = a + strideA * y + x * 3;
        auto right = b + strideB * y + x * 3;
        return abs(left[0] - right[0]) + abs(left[1] - right[1]) + abs(left[2] - right[2]) > 75;
    };
    int changed = 0, budget = int(((width + 11) / 12) * ((height + 11) / 12) * 0.045);
    for (int y = 0; y < height; y += 12)
        for (int x = 0; x < width; x += 12)
            if (different(x, y) && ++changed > budget)
                return 0;
    if (px < 0 || py < 0)
        return 1;
    changed = 0;
    for (int y = max(0, py - 22); y < min(height, py + 23); y += 2)
        for (int x = max(0, px - 22); x < min(width, px + 23); x += 2)
            if (different(x, y) && ++changed > 22)
                return 0;
    return 1;
}
// A small luminance grid for comparing progress, never a persisted screenshot.
API void SampleFrame(const BYTE *pixels, int stride, int width, int height, BYTE *grid)
{
    for (int j = 0; j < 96; j++)
        for (int i = 0; i < 160; i++)
        {
            int sum = 0;
            for (int sy = 0; sy < 4; sy++)
                for (int sx = 0; sx < 4; sx++)
                {
                    int y = (j * 8 + sy * 2 + 1) * height / (96 * 8);
                    int x = (i * 8 + sx * 2 + 1) * width / (160 * 8);
                    auto p = pixels + y * stride + x * 3;
                    sum += p[0] + 2 * p[1] + p[2];
                }
            *grid++ = BYTE(sum / 64);
        }
}
// A 160x96 luminance grid taken straight from the screen with GDI. Windows excluded from capture,
// such as Aster itself and the activity border, do not appear in it.
API int QuickSample(BYTE *grid)
{
    int w = GetSystemMetrics(SM_CXSCREEN), h = GetSystemMetrics(SM_CYSCREEN);
    HDC screen = GetDC(nullptr);
    if (!screen)
        return 0;
    HDC mem = CreateCompatibleDC(screen);
    BITMAPINFO info{};
    info.bmiHeader.biSize = sizeof info.bmiHeader;
    info.bmiHeader.biWidth = 160;
    info.bmiHeader.biHeight = -96;
    info.bmiHeader.biPlanes = 1;
    info.bmiHeader.biBitCount = 24;
    info.bmiHeader.biCompression = BI_RGB;
    void *bits = nullptr;
    HBITMAP bitmap = CreateDIBSection(mem, &info, DIB_RGB_COLORS, &bits, nullptr, 0);
    int ok = 0;
    if (bitmap && bits)
    {
        HGDIOBJ old = SelectObject(mem, bitmap);
        SetStretchBltMode(mem, HALFTONE);
        SetBrushOrgEx(mem, 0, 0, nullptr);
        ok = StretchBlt(mem, 0, 0, 160, 96, screen, 0, 0, w, h, SRCCOPY | CAPTUREBLT) ? 1 : 0;
        GdiFlush();
        if (ok)
            for (int y = 0; y < 96; y++)
            {
                auto row = static_cast<BYTE *>(bits) + y * 480;
                for (int x = 0; x < 160; x++)
                    *grid++ = BYTE((row[x * 3] + 2 * row[x * 3 + 1] + row[x * 3 + 2]) / 4);
            }
        SelectObject(mem, old);
        DeleteObject(bitmap);
    }
    DeleteDC(mem);
    ReleaseDC(nullptr, screen);
    return ok;
}
