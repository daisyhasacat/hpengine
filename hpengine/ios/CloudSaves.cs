#if IOS && SAVESPACE
using System.Runtime.InteropServices;
using Foundation;
using UIKit;

namespace HPEngine
{
    // Cloud saves through SaveSpace (libsavespace.a, linked when the build is given SaveSpaceLib; docs/building.md, Cloud saves). Before the
    // game starts its saves are synced; if this device and the cloud both changed them the player picks which to keep. While
    // playing, new saves are uploaded within a few seconds and saves from other devices arrive; going to the background sends
    // whatever is left. Without a SaveSpace login (Library/Application Support/SaveSpace/config.toml) nothing happens.
    static unsafe class CloudSaves
    {
        const string Lib = "__Internal";
        [DllImport(Lib)] static extern nint savespace_client_new(string clientDir, string gameId, string saveDir, string[] include, nuint count);
        [DllImport(Lib)] static extern byte savespace_is_logged_in(nint client);
        [DllImport(Lib)] static extern int savespace_sync(nint client, out SyncResult result);
        [DllImport(Lib)] static extern int savespace_resolve_conflicts(nint client, byte keepLocal, out SyncResult result);
        [DllImport(Lib)] static extern int savespace_start(nint client, nint callback, nint userData, uint scanSecs);
        [DllImport(Lib)] static extern void savespace_stop(nint client);
        [DllImport(Lib)] static extern nint savespace_last_error(nint client);

        [StructLayout(LayoutKind.Sequential)]
        struct SyncResult
        {
            public uint Uploaded, Downloaded, DeletedLocal, DeletedRemote, Conflicts, Pending;
            [MarshalAs(UnmanagedType.U1)] public bool LocalChanged;
        }

        // SDL3's SDL_MessageBoxButtonData and SDL_MessageBoxData.
        [StructLayout(LayoutKind.Sequential)]
        struct MessageBoxButton { public uint Flags; public int Id; public byte* Text; }
        [StructLayout(LayoutKind.Sequential)]
        struct MessageBox { public uint Flags; public nint Window; public byte* Title; public byte* Message; public int Count; public MessageBoxButton* Buttons; public nint Colors; }

        static nint client;
        static readonly object gate = new();
        static NSObject[] observers;

        // Syncs `saveDir` (saves matching `include`) as SaveSpace game `gameId` and keeps it synced while the app runs.
        public static void Start(nint sdl, string gameId, string saveDir, params string[] include)
        {
            try
            {
                // Library/Application Support (where the login is copied in); .NET's SpecialFolder.ApplicationData is not it on iOS.
                string support = NSFileManager.DefaultManager.GetUrls(NSSearchPathDirectory.ApplicationSupportDirectory, NSSearchPathDomain.User)[0].Path;
                string clientDir = Path.Combine(support, "SaveSpace");
                Directory.CreateDirectory(saveDir);
                client = savespace_client_new(clientDir, gameId, saveDir, include, (nuint)include.Length);
                if (client == 0 || savespace_is_logged_in(client) == 0)
                {
                    Console.WriteLine($"[SaveSpace] not logged in ({clientDir}/config.toml); cloud saves off");
                    return;
                }
                int status = savespace_sync(client, out SyncResult r);
                Console.WriteLine($"[SaveSpace] {gameId}: " + (status == 0
                    ? $"{r.Uploaded} sent, {r.Downloaded} received, {r.Conflicts} conflicts"
                    : $"sync failed ({status}): {Marshal.PtrToStringUTF8(savespace_last_error(client))}"));
                // No answer (the box failed to show): leave both versions, the cloud's under the save's name.
                if (status == 0 && r.Conflicts > 0 && AskKeepLocal(sdl) is bool keepLocal)
                {
                    status = savespace_resolve_conflicts(client, keepLocal ? (byte)1 : (byte)0, out r);
                    Console.WriteLine($"[SaveSpace] kept {(keepLocal ? "this device's" : "the cloud's")} saves: " + (status == 0
                        ? $"{r.Uploaded} sent, {r.Downloaded} received"
                        : $"failed ({status}): {Marshal.PtrToStringUTF8(savespace_last_error(client))}"));
                }
                Resume();
                var center = NSNotificationCenter.DefaultCenter;
                observers =
                [
                    center.AddObserver(UIApplication.DidEnterBackgroundNotification, _ => Flush()),
                    center.AddObserver(UIApplication.WillEnterForegroundNotification, _ => Resume()),
                ];
            }
            catch (Exception e)
            {
                // Cloud saves are optional: the game still starts.
                Console.Error.WriteLine("[SaveSpace] " + e);
            }
        }

        static void Resume()
        {
            lock (gate) savespace_start(client, 0, 0, 3);
        }

        // Going to the background: stop background syncing (which finishes the pass under way) and send what is left, within
        // the time iOS grants a background task.
        static void Flush()
        {
            var app = UIApplication.SharedApplication;
            nint task = 0;
            task = app.BeginBackgroundTask("SaveSpace", () => app.EndBackgroundTask(task));
            Task.Run(() =>
            {
                lock (gate)
                {
                    savespace_stop(client);
                    int status = savespace_sync(client, out SyncResult r);
                    Console.WriteLine($"[SaveSpace] background: " + (status == 0 ? $"{r.Uploaded} sent" : $"sync failed ({status})"));
                }
                app.BeginInvokeOnMainThread(() => app.EndBackgroundTask(task));
            });
        }

        static bool? AskKeepLocal(nint sdl)
        {
            string device = UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Pad ? "iPad" : "iPhone";
            string title = "Cloud Save Conflict";
            string message = $"The saves on this {device} and the saves in SaveSpace both changed since they last synced. Which should be kept?";
            string keepLocal = $"Overwrite the Cloud's Saves with This {device}'s", keepCloud = $"Overwrite This {device}'s Saves with the Cloud's";
            var show = (delegate* unmanaged[Cdecl]<MessageBox*, int*, byte>)NativeLibrary.GetExport(sdl, "SDL_ShowMessageBox");
            fixed (byte* t = Utf8(title), m = Utf8(message), l = Utf8(keepLocal), c = Utf8(keepCloud))
            {
                // No default button: Return and Escape must not pick for the player.
                var buttons = stackalloc MessageBoxButton[] { new() { Id = 1, Text = l }, new() { Id = 0, Text = c } };
                var box = new MessageBox { Flags = 0x20 /* WARNING */, Title = t, Message = m, Count = 2, Buttons = buttons };
                int id = 0;
                return show(&box, &id) != 0 ? id == 1 : null;
            }
        }

        static byte[] Utf8(string s) => System.Text.Encoding.UTF8.GetBytes(s + "\0");
    }
}
#endif
