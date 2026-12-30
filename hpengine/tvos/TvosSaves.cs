// NOT ORIGINAL (tvOS port): keeps saves and settings when tvOS purges Library/Caches. The only storage tvOS keeps for an app
// is its preferences, so a compressed copy of Save/save*.hp1sav, Save/GameSaveInfo* and HPEngineData/*.ini is kept in
// NSUserDefaults and files missing at start are written back. tvOS warns at 512 KB of preferences and ends the app at 1 MB:
// the copy stops at Budget, newest saves first (a save compresses to roughly 30-150 KB); the log names what did not fit.
#if TVOS
using System.IO.Compression;
using Foundation;

namespace HPEngine
{
    static class TvosSaves
    {
        const string Key = "HP1Files", NamesKey = "HP1Names";
        const int Budget = 480 * 1024;
        static readonly object _lock = new();
        static string _root, _stored;

        public static void Start(string root)
        {
            _root = root;
            ForgetSyncIfPurged();
            Restore();
            new Thread(Watch) { IsBackground = true, Name = "TvosSaves" }.Start();
        }

        // Everything small first (settings, slot infos), then the saves, newest first.
        static List<FileInfo> Files()
        {
            var files = new List<FileInfo>();
            void Add(string dir, string pattern)
            {
                var d = new DirectoryInfo(Path.Combine(_root, dir));
                if (d.Exists) files.AddRange(d.GetFiles(pattern).OrderByDescending(f => f.LastWriteTimeUtc));
            }
            Add("HPEngineData", "*.ini");
            Add("SaveSpace", "config.toml");   // the cloud saves' login (CloudSaves.cs)
            Add("Save", "GameSaveInfo*");
            Add("Save", "save*.hp1sav");
            return files;
        }

        static string Signature(List<FileInfo> files) =>
            string.Join("\n", files.Select(f => $"{f.FullName}|{f.Length}|{f.LastWriteTimeUtc.Ticks}"));

        // A change is stored once it is the same at two looks one second apart: not a file still being written.
        static void Watch()
        {
            string last = null;
            while (true)
            {
                Thread.Sleep(1000);
                try
                {
                    string now = Signature(Files());
                    if (now == last && now != _stored) Store();
                    last = now;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { last = null; }   // looked at again
            }
        }

        public static void Flush()
        {
            try { if (_root is not null && Signature(Files()) != _stored) Store(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.Error.WriteLine("[Saves] " + e.Message); }
        }

        static void Store()
        {
            lock (_lock)
            {
                var files = Files();
                using var all = new NSMutableDictionary();
                int total = 0;
                var left = new List<string>();
                foreach (var f in files)
                {
                    byte[] raw = File.ReadAllBytes(f.FullName);
                    byte[] packed = new byte[BrotliEncoder.GetMaxCompressedLength(raw.Length)];
                    if (!BrotliEncoder.TryCompress(raw, packed, out int n, quality: 9, window: 22)) throw new IOException("cannot compress " + f.Name);
                    if (total + n > Budget) { left.Add(f.Name); continue; }
                    total += n;
                    // value: write time (UTC ticks), then the compressed file
                    byte[] value = new byte[8 + n];
                    BitConverter.TryWriteBytes(value, f.LastWriteTimeUtc.Ticks);
                    packed.AsSpan(0, n).CopyTo(value.AsSpan(8));
                    all[new NSString(Path.GetRelativePath(_root, f.FullName))] = NSData.FromArray(value);
                }
                NSUserDefaults.StandardUserDefaults.SetValueForKey(all, new NSString(Key));
                using var names = NSArray.FromStrings(files.Select(f => Path.GetRelativePath(_root, f.FullName)).ToArray());
                NSUserDefaults.StandardUserDefaults.SetValueForKey(names, new NSString(NamesKey));
                NSUserDefaults.StandardUserDefaults.Synchronize();
                _stored = Signature(files);
                Console.WriteLine($"[Saves] {files.Count - left.Count} files kept in preferences, {total / 1024} KB"
                    + (left.Count == 0 ? "" : "; NOT kept (over the limit): " + string.Join(", ", left)));
            }
        }

        // A file tvOS purged must not look like a save the player deleted: SaveSpace would delete it in the cloud and on every
        // device. Without its record of the last sync, SaveSpace compares the files afresh and deletes nothing.
        static void ForgetSyncIfPurged()
        {
            string[] names = NSUserDefaults.StandardUserDefaults.StringArrayForKey(NamesKey);
            string state = Path.Combine(_root, "SaveSpace", "state", CloudGame + ".json");
            if (names is null || !File.Exists(state) || names.All(n => File.Exists(Path.Combine(_root, n)))) return;
            File.Delete(state);
            Console.WriteLine("[Saves] files are missing since the last run: the cloud sync compares all saves again");
        }
        public const string CloudGame = "hp1";

        static void Restore()
        {
            if (NSUserDefaults.StandardUserDefaults.DictionaryForKey(Key) is not NSDictionary all) return;
            int restored = 0;
            foreach (var (key, value) in all)
            {
                string path = Path.Combine(_root, key.ToString());
                if (File.Exists(path) || value is not NSData data) continue;
                try
                {
                    byte[] bytes = data.ToArray();
                    using var output = new MemoryStream();
                    using (var brotli = new BrotliStream(new MemoryStream(bytes, 8, bytes.Length - 8), CompressionMode.Decompress)) brotli.CopyTo(output);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllBytes(path, output.ToArray());
                    File.SetLastWriteTimeUtc(path, new DateTime(BitConverter.ToInt64(bytes), DateTimeKind.Utc));
                    restored++;
                }
                catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException) { Console.Error.WriteLine($"[Saves] {key} not restored: {e.Message}"); }
            }
            if (restored > 0) Console.WriteLine($"[Saves] {restored} files restored from preferences (tvOS had cleared the cache)");
        }
    }
}
#endif
