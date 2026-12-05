using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Playnite.SDK;

namespace RecompLauncherLibrary
{
    /// <summary>Snapshot of the parts of RecompLauncher's library.json we care about.</summary>
    public class LibrarySnapshot
    {
        /// <summary>Ids of saved games, in file order.</summary>
        public List<string> Saved { get; } = new List<string>();

        /// <summary>Installed games: id -> install path.</summary>
        public Dictionary<string, string> Installed { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

        public bool IsInstalled(string id) => Installed.ContainsKey(id);
    }

    public static class LibraryFile
    {
        private static readonly ILogger logger = LogManager.GetLogger();

        /// <summary>Set by the plugin: returns the RecompLauncher folder from the plugin settings.</summary>
        public static Func<string> LauncherDir { get; set; }

        public static string AppDataDir =>
            Path.Combine(Environment.ExpandEnvironmentVariables("%APPDATA%"), "com.recomplauncher.app");

        /// <summary>
        /// Folder holding library.json. A portable RecompLauncher keeps it in a "data" folder beside the exe;
        /// otherwise it lives in %APPDATA%\com.recomplauncher.app.
        /// </summary>
        public static string DataDir
        {
            get
            {
                try
                {
                    var launcherDir = LauncherDir?.Invoke();
                    if (!string.IsNullOrWhiteSpace(launcherDir))
                    {
                        var portable = Path.Combine(launcherDir, "data");
                        if (File.Exists(Path.Combine(portable, "library.json")))
                        {
                            return portable;
                        }
                    }
                }
                catch (Exception e)
                {
                    logger.Warn(e, "Failed to resolve portable RecompLauncher data folder");
                }
                return AppDataDir;
            }
        }

        public static string FilePath => Path.Combine(DataDir, "library.json");

        /// <summary>Reads library.json. Returns null if it is missing or cannot be parsed.</summary>
        public static LibrarySnapshot Read()
        {
            var path = FilePath;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    if (!File.Exists(path))
                    {
                        logger.Warn($"RecompLauncher library file not found: {path}");
                        return null;
                    }

                    JObject root;
                    // The launcher may be writing to it, so share generously.
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var sr = new StreamReader(fs))
                    using (var jr = new JsonTextReader(sr))
                    {
                        root = JObject.Load(jr);
                    }

                    return Parse(root);
                }
                catch (Exception e) when (e is IOException || e is JsonException)
                {
                    // Likely caught mid-write; retry shortly.
                    if (attempt == 2)
                    {
                        logger.Error(e, "Failed to read RecompLauncher library.json");
                        return null;
                    }
                    Thread.Sleep(250);
                }
                catch (Exception e)
                {
                    logger.Error(e, "Failed to read RecompLauncher library.json");
                    return null;
                }
            }
            return null;
        }

        private static LibrarySnapshot Parse(JObject root)
        {
            var snap = new LibrarySnapshot();

            // Saved games live under settings.ui.saved ({ id: timestamp }).
            // Also accept settings.saved, as an object or an array of ids.
            var settings = root["settings"] as JObject;
            AddSaved(snap, settings?["ui"]?["saved"]);
            AddSaved(snap, settings?["saved"]);

            var installed = root["installed"] as JObject;
            if (installed != null)
            {
                foreach (var prop in installed.Properties())
                {
                    var path = (prop.Value as JObject)?["path"]?.Value<string>();
                    snap.Installed[prop.Name] = path ?? string.Empty;
                }
            }

            return snap;
        }

        private static void AddSaved(LibrarySnapshot snap, JToken token)
        {
            if (token is JObject obj)
            {
                foreach (var prop in obj.Properties())
                {
                    if (!snap.Saved.Contains(prop.Name))
                    {
                        snap.Saved.Add(prop.Name);
                    }
                }
            }
            else if (token is JArray arr)
            {
                foreach (var item in arr)
                {
                    var id = item.Type == JTokenType.String ? item.Value<string>() : null;
                    if (!string.IsNullOrEmpty(id) && !snap.Saved.Contains(id))
                    {
                        snap.Saved.Add(id);
                    }
                }
            }
        }
    }
}
