// NOT ORIGINAL (tvOS port): the Siri Remote as a small gamepad while no controller is connected. SDL reports its buttons as
// keys: arrows, Return (centre), Escape (Back/Menu), Pause (Play/Pause). They become the raw pad state Core's gamepad support
// reads, and do not also reach the game as keys. Enough for the menus and to walk about; the game itself wants a controller.
//   arrows   d-pad (menus, and UEInput.DPadMoves)         centre       South: click, jump
//   Back     Start: the book / Escape                    Play/Pause   West: cast
// Window thread only: Feed from the event loop, Read through the pad read.
using System;
using HP1.UEScript;
using SDL;

namespace HPEngine.Input
{
    public static class TvRemote
    {
        public static readonly bool Enabled = OperatingSystem.IsTvOS();
        // A swipe's key goes down and up within one event pump: _pressed keeps it for the next read.
        static uint _held, _pressed;

        static int Button(SDL_Scancode key) => key switch
        {
            SDL_Scancode.SDL_SCANCODE_UP => UEInput.PadDPadUp,
            SDL_Scancode.SDL_SCANCODE_DOWN => UEInput.PadDPadDown,
            SDL_Scancode.SDL_SCANCODE_LEFT => UEInput.PadDPadLeft,
            SDL_Scancode.SDL_SCANCODE_RIGHT => UEInput.PadDPadRight,
            SDL_Scancode.SDL_SCANCODE_RETURN => UEInput.PadSouth,
            SDL_Scancode.SDL_SCANCODE_ESCAPE => UEInput.PadStart,
            SDL_Scancode.SDL_SCANCODE_PAUSE => UEInput.PadWest,
            _ => -1,
        };

        // true: the event was the remote's and does not go to the game as a key.
        public static bool Feed(in SDL_Event e)
        {
            if (!Enabled) return false;
            var type = (SDL_EventType)e.type;
            if (type == SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST) _held = _pressed = 0;
            if (type is not (SDL_EventType.SDL_EVENT_KEY_DOWN or SDL_EventType.SDL_EVENT_KEY_UP)) return false;
            int button = Button(e.key.scancode);
            if (button < 0) return false;
            uint bit = 1u << button;
            if (type == SDL_EventType.SDL_EVENT_KEY_UP) _held &= ~bit;
            else if (!e.key.repeat) { _held |= bit; _pressed |= bit; }
            return true;
        }

        public static bool Read(out UEInput.GamepadState s)
        {
            uint buttons = _held | _pressed;
            _pressed = 0;
            if (SdlGamepad.Read(out s)) return true;
            s = new UEInput.GamepadState { Type = "SDL_GAMEPAD_TYPE_STANDARD", Faces = "A B X Y", Buttons = buttons };
            return true;
        }
    }
}
