// NOT ORIGINAL (tvOS port): start-up on Apple TV. The game data is inside the app (hpengine/tvos/build.sh), so nothing is
// streamed or downloaded. The engine reads it there; the bundle is read-only (and tvOS refuses links into it), so saves,
// settings and logs are in Library/Caches/HP1 (PlayerDir), the only place an app may write. tvOS may purge Caches while the
// app is not running: TvosSaves restores saves and settings.
#if TVOS
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Foundation;

namespace HPEngine
{
    static unsafe partial class Program
    {
        static string[] tvosArgs;
        static nint sdlLibrary;

        static int RunTvos(string[] args)
        {
            nint sdl = sdlLibrary = NativeLibrary.Load(Path.Combine(NSBundle.MainBundle.BundlePath, "Frameworks", "SDL3.framework", "SDL3"));
            NativeLibrary.SetDllImportResolver(typeof(SDL.SDL3).Assembly, (name, _, _) => name == "SDL3" ? sdl : 0);
            HP1.UEScript.UEInput.DPadMoves = true;
            tvosArgs = args.Length > 0 ? args : NSProcessInfo.ProcessInfo.Arguments.Skip(1).ToArray();
            // The Siri Remote as keys (Input/TvRemote.cs), not as a joystick: as one it could be the first pad SdlGamepad opens
            // and hide the real controller.
            SDL.SDL3.SDL_SetHint("SDL_TV_REMOTE_AS_JOYSTICK", "0");
            SDL.SDL3.SDL_SetHint("SDL_TOUCH_MOUSE_EVENTS", "0");

            // SDL owns UIApplicationMain and calls the engine on UIKit's main thread.
            var runApp = (delegate* unmanaged[Cdecl]<int, byte**, delegate* unmanaged[Cdecl]<int, byte**, int>, void*, int>)
                NativeLibrary.GetExport(sdl, "SDL_RunApp");
            return runApp(0, null, &TvosMain, null);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static int TvosMain(int argc, byte** argv)
        {
            try
            {
                if (tvosArgs.Contains("--root") || tvosArgs.Contains("--selftest-gpu")) return Run(tvosArgs);

                string bundled = Path.Combine(NSBundle.MainBundle.BundlePath, "game");
                if (Packaging.InstallRoot.Missing(bundled) is string why)
                {
                    string message = $"This build has no game data ({why}). Build it with hpengine/tvos/build.sh and HP1_DATA set to an installed copy.";
                    Console.Error.WriteLine(message);
                    FatalBox(message);
                    return Packaging.InstallRoot.ExitCode;
                }
                string caches = NSSearchPath.GetDirectories(NSSearchPathDirectory.CachesDirectory, NSSearchPathDomain.User)[0];
                PlayerDir = Path.Combine(caches, "HP1");
                Directory.CreateDirectory(Path.Combine(PlayerDir, "Save"));
                TvosMemory.Watch();
                TvosSaves.Start(PlayerDir);
#if SAVESPACE
                CloudSaves.Start(sdlLibrary, Path.Combine(PlayerDir, "SaveSpace"), TvosSaves.CloudGame, Path.Combine(PlayerDir, "Save"), "save*.hp1sav", "GameSaveInfo*");
#endif
                try { return Run(["--root", bundled, .. tvosArgs]); }
                finally { TvosSaves.Flush(); }
            }
            catch (Exception error)
            {
                // Managed exceptions cannot cross the native SDL_main callback.
                Console.Error.WriteLine(error);
                return 1;
            }
        }
    }
}
#endif
