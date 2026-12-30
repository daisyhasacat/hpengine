// TV STREAMING (NOT ORIGINAL; platform, macOS only, off unless HPENGINE_TV=1) — the window, sound and gamepad on an Apple TV
// over the local network (tv/README.md, native half tv/hptv.m). While a TV has the game, the window is transparent and
// silent on the Mac, frames are drawn at the TV's size and follow its clock, and the gamepad is the TV's. Presentation and
// input device only: Core sees a window of the TV's size, with the focus, and a gamepad.
using System.Runtime.InteropServices;
using HP1.UEScript;
using SDL;
using static SDL.SDL3;

namespace HPEngine
{
    public static unsafe class TvStream
    {
        public static readonly bool Enabled = OperatingSystem.IsMacOS() && Environment.GetEnvironmentVariable("HPENGINE_TV") == "1";
        static bool _started;
        static volatile bool _audio;

        // A TV has the game (window thread; Poll sets it once per loop iteration, so it does not change within one).
        public static bool On { get; private set; }
        public static (int W, int H) Size { get; private set; }

        // The window loop's Core tick follows the TV's refresh: RenderToWindow waits for the next one, and a tick is due
        // when it returns even if the Mac's clock says a little less than a step has passed.
        public const double Early = 0.75;

        public static void Start(SDL_Window* window, string game)
        {
            if (!Enabled) return;
            IntPtr ns = SDL_GetPointerProperty(SDL_GetWindowProperties(window), SDL_PROP_WINDOW_COCOA_WINDOW_POINTER, IntPtr.Zero);
            _started = _audio = ns != IntPtr.Zero && hptv_start(ns, game) != 0;
            // Started by the TV's launcher (DM_TV_LAUNCHED): the TV is about to connect. HP2 fixes its menu scale at the first
            // frame (HPEngineProgram, the warm-up ticks), so that frame should have the TV's size already.
            if (_started && Environment.GetEnvironmentVariable("DM_TV_LAUNCHED") == "1") hptv_wait(6);
            Poll();
            Console.WriteLine($"[TV] {(_started ? "a TV can show this game" : "streaming did not start")}");
        }

        // Once per window loop iteration: takes over whether a TV has the game, and its size.
        public static void Poll()
        {
            if (!_started) return;
            int w, h;
            bool on = hptv_on(&w, &h) != 0;
            if (on) Size = (w, h);
            if (on == On) return;
            On = on;
            Console.WriteLine(on ? $"[TV] on the TV, {w}x{h}" : "[TV] back on the Mac");
        }

        public static void Pace() => hptv_pace();
        public static void Stop() { if (_started) hptv_stop(); _started = _audio = false; }

        // Audio device thread. true: the Mac stays silent.
        public static bool Audio(float* stereo, int frames, int rate) => _audio && hptv_audio(stereo, frames, rate) != 0;

        // The Mac's window, focus, pointer and mouse do not reach the game while a TV has it: the player is elsewhere.
        public static bool Ignores(SDL_EventType t) => On && t is (SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST or SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED
            or SDL_EventType.SDL_EVENT_WINDOW_MINIMIZED or SDL_EventType.SDL_EVENT_WINDOW_RESTORED or SDL_EventType.SDL_EVENT_MOUSE_MOTION
            or SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN or SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP or SDL_EventType.SDL_EVENT_MOUSE_WHEEL);

        [StructLayout(LayoutKind.Sequential)]
        struct Pad { public int Connected; public uint Buttons; public float Lx, Ly, Rx, Ry, Lt, Rt; }   // nxtv_pad
        // nxtv.h's bit -> SDL_GamepadButton (both by position)
        static readonly SDL_GamepadButton[] Buttons =
        {
            SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_EAST, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST,
            SDL_GamepadButton.SDL_GAMEPAD_BUTTON_NORTH, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_SHOULDER, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER,
            SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_STICK, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_STICK, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START,
            SDL_GamepadButton.SDL_GAMEPAD_BUTTON_BACK, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_LEFT, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_UP,
            SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_RIGHT, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_DOWN,
        };
        public static bool ReadPad(out UEInput.GamepadState s)
        {
            s = default;
            Pad p;
            if (!On || hptv_pad(&p) == 0) return false;
            static short Axis(float v) => (short)MathF.Round(Math.Clamp(v, -1f, 1f) * 32767f);
            s.LeftX = Axis(p.Lx); s.LeftY = Axis(-p.Ly); s.RightX = Axis(p.Rx); s.RightY = Axis(-p.Ry);   // SDL: down is positive
            s.LeftTrigger = Axis(p.Lt); s.RightTrigger = Axis(p.Rt);
            for (int b = 0; b < Buttons.Length; b++) if ((p.Buttons >> b & 1) != 0) s.Buttons |= 1u << (int)Buttons[b];
            s.Type = "SDL_GAMEPAD_TYPE_XBOXONE"; s.Faces = "A B X Y";
            return true;
        }

        const string Lib = "hptv";
        [DllImport(Lib)] static extern int hptv_start(IntPtr nsWindow, [MarshalAs(UnmanagedType.LPUTF8Str)] string game);
        [DllImport(Lib)] static extern void hptv_wait(double seconds);
        [DllImport(Lib)] static extern void hptv_stop();
        [DllImport(Lib)] static extern int hptv_on(int* w, int* h);
        [DllImport(Lib)] static extern void hptv_pace();
        [DllImport(Lib)] static extern int hptv_audio(float* stereo, int frames, int rate);
        [DllImport(Lib)] static extern int hptv_pad(Pad* p);
    }
}
