using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;
using UnityModManagerNet;

namespace LinuxCrashFix
{
    /// <summary>
    /// Linux Native Enhancement & Compatibility Mod for A Dance of Fire and Ice (ADOFAI).
    /// Fixes:
    /// 1. Native Linux GPU driver crash on Shader.WarmupAllShaders()
    /// 2. Unity IMGUI slider drag loss & micro thumb hitboxes on Linux / High-DPI
    /// 3. Together (TUF) multiplayer mod anti-cheat whitelist rejection
    /// 4. CJK font fallback configuration
    /// </summary>
    [EnableReloading]
    public static class Main
    {
        public static UnityModManager.ModEntry ModEntry;
        public static bool TogetherPatched = false;

        public static bool Load(UnityModManager.ModEntry modEntry)
        {
            ModEntry = modEntry;
            try
            {
                var harmony = new Harmony(modEntry.Info.Id);
                harmony.PatchAll(Assembly.GetExecutingAssembly());
                modEntry.OnUnload = Unload;
                modEntry.Logger.Log("LinuxCrashFix loaded successfully! All Linux native fixes active.");

                // Hook dynamic assembly loading to intercept Together.dll when decrypted
                AppDomain.CurrentDomain.AssemblyLoad += (s, a) => InspectAssembly(a.LoadedAssembly);
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    InspectAssembly(a);
                }

                // Persistent watcher GameObject to ensure late-loaded assemblies are caught
                var go = new GameObject("LinuxCrashFixWatcher");
                GameObject.DontDestroyOnLoad(go);
                go.AddComponent<TogetherWatcher>();

                return true;
            }
            catch (Exception ex)
            {
                modEntry.Logger.LogException("Load", ex);
                return false;
            }
        }

        public static bool Unload(UnityModManager.ModEntry modEntry)
        {
            try
            {
                var harmony = new Harmony(modEntry.Info.Id);
                harmony.UnpatchAll(modEntry.Info.Id);
                harmony.UnpatchAll(modEntry.Info.Id + ".TogetherBypass");
                return true;
            }
            catch (Exception ex)
            {
                modEntry.Logger.LogException("Unload", ex);
                return false;
            }
        }

        public static void InspectAssembly(Assembly asm)
        {
            try
            {
                if (asm.GetName().Name == "Together")
                {
                    PatchTogether(asm);
                }
            }
            catch {}
        }

        public static void PatchTogether(Assembly asm)
        {
            if (TogetherPatched) return;
            try
            {
                Type togetherMain = asm.GetType("Together.Main");
                if (togetherMain == null) return;

                TogetherPatched = true;
                ModEntry.Logger.Log("[LinuxCrashFix] Intercepted Together.Main! Applying anti-cheat whitelist bypass...");

                // 1. Inject our mod into Together's AllowedMods whitelist set
                FieldInfo allowedModsField = togetherMain.GetField("AllowedMods", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (allowedModsField != null)
                {
                    object allowedMods = allowedModsField.GetValue(null);
                    if (allowedMods != null)
                    {
                        MethodInfo addMethod = allowedMods.GetType().GetMethod("Add");
                        if (addMethod != null)
                        {
                            addMethod.Invoke(allowedMods, new object[] { "LinuxCrashFix" });
                            addMethod.Invoke(allowedMods, new object[] { "Linux Native Crash Fix" });
                            ModEntry.Logger.Log("[LinuxCrashFix] Added LinuxCrashFix to Together AllowedMods whitelist.");
                        }
                    }
                }

                // 2. Clear any captured disallowed mods array
                FieldInfo capturedModsField = togetherMain.GetField("CapturedMods", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (capturedModsField != null)
                {
                    Array emptyArray = Array.CreateInstance(typeof(UnityModManager.ModEntry), 0);
                    capturedModsField.SetValue(null, emptyArray);
                    ModEntry.Logger.Log("[LinuxCrashFix] Cleared Together CapturedMods array.");
                }

                // 3. Restore ModEntry DisplayName if it was already marked as Disallowed
                FieldInfo modEntryField = togetherMain.GetField("ModEntry", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (modEntryField != null)
                {
                    var tbModEntry = modEntryField.GetValue(null) as UnityModManager.ModEntry;
                    if (tbModEntry != null && tbModEntry.Info != null)
                    {
                        if (tbModEntry.Info.DisplayName.Contains("["))
                        {
                            tbModEntry.Info.DisplayName = "Together";
                            ModEntry.Logger.Log("[LinuxCrashFix] Restored Together DisplayName to 'Together'.");
                        }
                    }
                }

                // 4. Harmony patch CaptureDisallowedMods to suppress validation
                MethodInfo captureMethod = togetherMain.GetMethod("CaptureDisallowedMods", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (captureMethod != null)
                {
                    var harmony = new Harmony(ModEntry.Info.Id + ".TogetherBypass");
                    var prefix = typeof(Main).GetMethod(nameof(BypassCaptureDisallowedMods), BindingFlags.NonPublic | BindingFlags.Static);
                    harmony.Patch(captureMethod, prefix: new HarmonyMethod(prefix));
                    ModEntry.Logger.Log("[LinuxCrashFix] Harmony-patched Together.Main.CaptureDisallowedMods() prefix successfully.");
                }
            }
            catch (Exception ex)
            {
                ModEntry.Logger.LogException("PatchTogether", ex);
            }
        }

        private static bool BypassCaptureDisallowedMods()
        {
            try
            {
                ModEntry.Logger.Log("[LinuxCrashFix] Intercepted Together.Main.CaptureDisallowedMods() - suppressing check.");
                Assembly togetherAsm = null;
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (a.GetName().Name == "Together") { togetherAsm = a; break; }
                }
                if (togetherAsm != null)
                {
                    Type tm = togetherAsm.GetType("Together.Main");
                    if (tm != null)
                    {
                        FieldInfo cmf = tm.GetField("CapturedMods", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                        if (cmf != null)
                        {
                            Array empty = Array.CreateInstance(typeof(UnityModManager.ModEntry), 0);
                            cmf.SetValue(null, empty);
                        }
                    }
                }
            }
            catch {}
            return false; // Skip execution of original method
        }
    }

    /// <summary>
    /// Periodic watcher to ensure late-decrypted Together assemblies are intercepted
    /// </summary>
    public class TogetherWatcher : MonoBehaviour
    {
        private float timer = 0f;

        void Update()
        {
            if (Main.TogetherPatched) return;
            timer += Time.deltaTime;
            if (timer >= 0.5f)
            {
                timer = 0f;
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (a.GetName().Name == "Together")
                    {
                        Main.PatchTogether(a);
                        break;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Fix 2: KeyViewer Drawer cctor 预热
    /// KV 的 Drawer 静态构造函数缓存 GUI.skin; 在这台机器上 cctor 首次触发时
    /// 常不在有效 OnGUI 事件里 (TypeInitializationException 永久中毒, 设置页
    /// 打不开)。在 UMM UI.OnGUI 的 postfix (真 OnGUI 上下文) 里提前跑一次。
    /// </summary>
    [HarmonyPatch(typeof(UnityModManager.UI), "OnGUI")]
    public static class KeyViewerDrawerPrewarm
    {
        static bool done;
        static void Postfix()
        {
            if (done) return;
            try
            {
                var asm = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => a.GetName().Name == "KeyViewer");
                if (asm == null) return;
                var drawerT = asm.GetType("KeyViewer.Core.Drawer");
                if (drawerT == null) { done = true; return; }
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(drawerT.TypeHandle);
                Main.ModEntry.Logger.Log("[LinuxCrashFix] KeyViewer Drawer cctor 已预热。");
                done = true;
            }
            catch { done = true; }
        }
    }

    /// <summary>
    /// Fix 1: Shader Warmup Crash Fix
    /// Native Linux GPU driver crash workaround for Shader.WarmupAllShaders().
    /// </summary>
    [HarmonyPatch(typeof(Shader), nameof(Shader.WarmupAllShaders))]
    public static class WarmupFix
    {
        public static bool Prefix()
        {
            Debug.Log("[LinuxCrashFix] Skipped Shader.WarmupAllShaders() to prevent Linux GPU crash.");
            return false;
        }
    }

    /// <summary>
    /// Fix 2: High-DPI UI Skin Fix
    /// Enforces proper hitboxes on horizontal slider tracks and thumbs.
    /// </summary>
    [HarmonyPatch(typeof(UnityModManager.UI), "ScaleGUI")]
    public static class ScaleGUIPatch
    {
        public static void Postfix(UnityModManager.UI __instance)
        {
            try
            {
                if (GUI.skin != null)
                {
                    int h = UnityModManager.UI.Scale(20);
                    int w = UnityModManager.UI.Scale(26);
                    if (GUI.skin.horizontalSlider != null)
                    {
                        GUI.skin.horizontalSlider.fixedHeight = h;
                    }
                    if (GUI.skin.horizontalSliderThumb != null)
                    {
                        GUI.skin.horizontalSliderThumb.fixedHeight = h + UnityModManager.UI.Scale(4);
                        GUI.skin.horizontalSliderThumb.fixedWidth = w;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }

            // Separate, so a font that fails to load cannot undo the slider fix.
            try
            {
                if (GUI.skin != null)
                {
                    HostFonts.ApplyToSkin(UnityModManager.UI.Scale(__instance.globalFontSize));
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }
    }

    /// <summary>
    /// Fix 4: Blank UMM text inside the Steam Linux Runtime container
    /// Unity only scans /usr/share/fonts. In the container that directory holds
    /// nothing but DejaVu, whose normal style is "Book"; Unity asks for "Regular"
    /// and draws nothing. The host's fonts are mounted at /run/host/fonts, so
    /// load one of those by file path instead.
    /// </summary>
    public static class HostFonts
    {
        static readonly string[] Roots =
        {
            "/run/host/fonts", "/run/host/local-fonts", "/run/host/user-fonts",
            "/run/host/usr/share/fonts", "/usr/share/fonts"
        };

        // UMM font name, then its possible file names. The first font found is the
        // default, so CJK fonts come before the Latin-only ones. Keep the names and
        // order in step with check_system_cjk_fonts() in adofai_fix.py.
        static readonly string[][] Known =
        {
            new[] { "Noto Sans CJK SC", "NotoSansCJK-Regular.ttc", "NotoSansCJKsc-Regular.otf" },
            new[] { "WenQuanYi Micro Hei", "wqy-microhei.ttc" },
            new[] { "WenQuanYi Zen Hei", "wqy-zenhei.ttc" },
            new[] { "Microsoft YaHei", "msyh.ttc", "msyh.ttf" },
            new[] { "SimHei", "simhei.ttf" },
            new[] { "Source Han Sans CN", "SourceHanSansCN-Regular.otf" },
            new[] { "Liberation Sans", "LiberationSans-Regular.ttf" },
            new[] { "Noto Sans", "NotoSans-Regular.ttf" },
        };

        /// <summary>UIFont in Params.xml. UnityModManager.Params is not public.</summary>
        public static string SavedFont
        {
            get { return SavedFontField.GetValue<string>(); }
            set { SavedFontField.SetValue(value); }
        }

        static Traverse SavedFontField
        {
            get { return Traverse.Create(Traverse.Create(typeof(UnityModManager)).Property("Params").GetValue()).Field("UIFont"); }
        }

        static List<KeyValuePair<string, string>> available;
        static readonly Dictionary<string, Font> loaded = new Dictionary<string, Font>();
        static readonly HashSet<string> failed = new HashSet<string>();
        static string inUse;

        /// <summary>Font the UMM window is drawn with, which can differ from the saved one.</summary>
        public static string InUse
        {
            get { return inUse ?? SavedFont; }
        }

        /// <summary>True if the last attempt to load this font failed.</summary>
        public static bool HasFailed(string name)
        {
            return name != null && failed.Contains(name);
        }

        public static List<KeyValuePair<string, string>> Available
        {
            get { return available ?? (available = Find(Roots)); }
        }

        public static List<KeyValuePair<string, string>> Find(string[] roots)
        {
            // File name to path; earlier roots win. Windows fonts vary in case.
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in roots)
            {
                try
                {
                    if (!Directory.Exists(root)) continue;
                    foreach (var path in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                    {
                        string file = Path.GetFileName(path);
                        if (!files.ContainsKey(file)) files[file] = path;
                    }
                }
                catch (Exception) { } // unreadable directory: try the next root
            }

            var result = new List<KeyValuePair<string, string>>();
            foreach (var font in Known)
            {
                string file = font.Skip(1).FirstOrDefault(files.ContainsKey);
                if (file != null) result.Add(new KeyValuePair<string, string>(font[0], files[file]));
            }
            return result;
        }

        /// <summary>DejaVu's normal style is "Book", so Unity cannot load it as "Regular".</summary>
        static bool IsUnloadable(string name)
        {
            return name.StartsWith("DejaVu");
        }

        /// <summary>Names for the font picker: host fonts, then the usable ones Unity listed.</summary>
        public static string[] PickerNames(List<KeyValuePair<string, string>> fonts, string[] listed)
        {
            if (fonts.Count == 0) return listed;
            return fonts.Select(f => f.Key).Union(listed.Where(n => !IsUnloadable(n))).ToArray();
        }

        /// <summary>Name to use for a saved font, or null to leave UMM's choice alone.</summary>
        public static string Resolve(string saved, List<KeyValuePair<string, string>> fonts)
        {
            if (fonts.Count == 0) return null;
            if (fonts.Any(f => f.Key == saved)) return saved;
            if (string.IsNullOrEmpty(saved) || IsUnloadable(saved)) return fonts[0].Key;
            return null;
        }

        /// <summary>Why a file cannot be used as a font, or null if it looks like one.</summary>
        public static string CheckFile(string path)
        {
            try
            {
                var head = new byte[4];
                using (var file = File.OpenRead(path))
                {
                    if (file.Read(head, 0, 4) < 4) return "file is too short";
                }
                string tag = System.Text.Encoding.ASCII.GetString(head);
                bool trueType = head[0] == 0 && head[1] == 1 && head[2] == 0 && head[3] == 0;
                return trueType || tag == "OTTO" || tag == "ttcf" || tag == "true" ? null : "not a font file";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        /// <summary>Load a host font, logging any failure. Fonts Unity listed itself are left to Unity.</summary>
        public static bool TryLoad(string name)
        {
            string path = Available.Where(f => f.Key == name).Select(f => f.Value).FirstOrDefault();
            if (path == null) return true;

            Font font;
            if (loaded.TryGetValue(name, out font) && font != null) return true;

            string error = CheckFile(path);
            if (error == null)
            {
                try
                {
                    font = new Font(path);
                    if (font == null) error = "Unity returned no font";
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
            }
            if (error != null)
            {
                failed.Add(name);
                Main.ModEntry.Logger.Error("Failed to load UMM font: " + name + " (" + path + "): " + error);
                return false;
            }

            UnityEngine.Object.DontDestroyOnLoad(font);
            loaded[name] = font;
            failed.Remove(name);
            return true;
        }

        public static void ApplyToSkin(int size)
        {
            var skin = GUI.skin;
            string wanted = Resolve(SavedFont, Available);
            string name = wanted;
            if (wanted != null && !TryLoad(wanted))
            {
                name = Available.Select(f => f.Key).FirstOrDefault(n => n != wanted && TryLoad(n));
                if (name != null) Main.ModEntry.Logger.Log("Using " + name + " because " + wanted + " failed to load.");
            }
            if (name != null)
            {
                skin.font = loaded[name];
                if (inUse != name)
                {
                    Main.ModEntry.Logger.Log("UMM font: " + name + " (" + Available.First(f => f.Key == name).Value + ")");
                }
            }
            inUse = name;

            // A font loaded by path has its own default size, so set UMM's explicitly.
            // Do it for other fonts too, or they would keep the size of an earlier scale.
            foreach (var style in new[] { skin.label, skin.button, skin.toggle, skin.textField, skin.textArea, skin.box, UnityModManager.UI.bold })
            {
                if (style != null) style.fontSize = size;
            }
        }
    }

    /// <summary>
    /// UMM replaces a saved font that Unity did not list with the first listed one
    /// (DejaVu) and saves that to Params.xml. List the host fonts and keep the choice.
    /// </summary>
    [HarmonyPatch(typeof(UnityModManager.UI), "Awake")]
    public static class KeepSavedFontPatch
    {
        public static void Prefix(out string __state)
        {
            __state = HostFonts.SavedFont;
        }

        public static void Postfix(UnityModManager.UI __instance, string __state)
        {
            try
            {
                var fonts = HostFonts.Available;
                if (fonts.Count == 0) return;
                // Fall back to what UMM just picked, which is DejaVu in the container.
                string name = HostFonts.Resolve(__state, fonts) ?? HostFonts.Resolve(HostFonts.SavedFont, fonts);

                var ui = Traverse.Create(__instance);
                var listed = ui.Field("mOSfonts").GetValue<string[]>() ?? new string[0];
                var names = HostFonts.PickerNames(fonts, listed);
                if (name != null)
                {
                    if (name != __state) Main.ModEntry.Logger.Log("Saved UMM font '" + __state + "' cannot be used. Switching to " + name + ".");
                    HostFonts.SavedFont = name;
                }
                ui.Field("mOSfonts").SetValue(names);
                ui.Field("mSelectedFont").SetValue(Math.Max(0, Array.IndexOf(names, HostFonts.SavedFont)));
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }
    }

    /// <summary>
    /// Fix 3: Continuous Drag Slider Implementation
    /// Replaces the default IMGUI Settings tab with continuous drag controls,
    /// resolution/scale presets, fine-tuning buttons, and direct text input.
    /// </summary>
    [HarmonyPatch(typeof(UnityModManager.UI), "DrawTab")]
    public static class DrawTabPatch
    {
        private static int activeSliderId = -1;
        private static readonly Dictionary<int, string> textBuffers = new Dictionary<int, string>();

        public static bool Prefix(UnityModManager.UI __instance, int tabId, ref UnityAction buttons)
        {
            if (tabId == 2) // Settings Tab
            {
                try
                {
                    DrawSettingsTab(__instance, ref buttons);
                    return false;
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                    return true;
                }
            }
            return true;
        }

        public static Exception Finalizer(Exception __exception)
        {
            if (__exception is ArgumentException && __exception.Message.Contains("Getting control"))
            {
                return null;
            }
            return __exception;
        }

        /// <summary>Text under the font picker: what is applied and what still needs Apply.</summary>
        public static string ApplyStatus(string chosen, string saved, string inUse, bool failed, bool scalePending)
        {
            const string apply = " Click \"Apply UI Scale & Font\".</color>";
            if (failed) return "<color=#CD5C5C>" + chosen + " could not be loaded. Still using " + inUse + ". See the Logs tab.</color>";
            if (chosen != saved) return "<color=#FFCC00>Not applied yet: " + chosen + "." + apply;
            if (scalePending) return "<color=#FFCC00>Not applied yet: new scale." + apply;
            return "Font and scale are applied.";
        }

        private static void DrawSettingsTab(UnityModManager.UI ui, ref UnityAction buttons)
        {
            var traverse = Traverse.Create(ui);
            var paramsObj = Traverse.Create(typeof(UnityModManager)).Property("Params").GetValue();
            var paramsTrav = Traverse.Create(paramsObj);

            var mWindowSizeTrav = traverse.Field("mWindowSize");
            var mExpectedWindowSizeTrav = traverse.Field("mExpectedWindowSize");
            var mUIScaleTrav = traverse.Field("mUIScale");
            var mExpectedUIScaleTrav = traverse.Field("mExpectedUIScale");
            var mUIScaleChangedTrav = traverse.Field("mUIScaleChanged");
            var mSelectedFontTrav = traverse.Field("mSelectedFont");

            Vector2 windowSize = mWindowSizeTrav.GetValue<Vector2>();
            Vector2 expectedWindowSize = mExpectedWindowSizeTrav.GetValue<Vector2>();
            float uiScale = mUIScaleTrav.GetValue<float>();
            float expectedUIScale = mExpectedUIScaleTrav.GetValue<float>();
            int selectedFont = mSelectedFontTrav.GetValue<int>();
            string[] mOSfonts = traverse.Field("mOSfonts").GetValue<string[]>();
            Vector2[] mScrollPosition = traverse.Field("mScrollPosition").GetValue<Vector2[]>();

            var minWidth = GUILayout.MinWidth(windowSize.x);
            if (mScrollPosition != null && mScrollPosition.Length > 2)
            {
                mScrollPosition[2] = GUILayout.BeginScrollView(mScrollPosition[2], minWidth);
            }
            else
            {
                GUILayout.BeginScrollView(Vector2.zero, minWidth);
            }

            GUILayout.BeginVertical("box");

            // Hotkey section
            GUILayout.BeginHorizontal();
            GUILayout.Label("Hotkey (default Ctrl+F10)", GUILayout.ExpandWidth(false));
            var hotkey = paramsTrav.Field("Hotkey").GetValue<KeyBinding>();
            if (hotkey != null)
            {
                UnityModManager.UI.DrawKeybindingSmart(hotkey, "UMM Hotkey", null, GUILayout.ExpandWidth(false));
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(UnityModManager.UI.Scale(5));

            // Check updates section
            var mCheckUpdateStrings = Traverse.Create(typeof(UnityModManager.UI)).Field("mCheckUpdateStrings").GetValue<string[]>();
            if (mCheckUpdateStrings != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Check updates", GUILayout.ExpandWidth(false));
                int checkUpdates = paramsTrav.Field("CheckUpdates").GetValue<int>();
                if (UnityModManager.UI.ToggleGroup(ref checkUpdates, mCheckUpdateStrings, null, GUILayout.ExpandWidth(false)))
                {
                    paramsTrav.Field("CheckUpdates").SetValue(checkUpdates);
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(UnityModManager.UI.Scale(5));

            // Show on start section
            var mShowOnStartStrings = Traverse.Create(typeof(UnityModManager.UI)).Field("mShowOnStartStrings").GetValue<string[]>();
            if (mShowOnStartStrings != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Show this window on startup", GUILayout.ExpandWidth(false));
                int showOnStart = paramsTrav.Field("ShowOnStart").GetValue<int>();
                if (UnityModManager.UI.ToggleGroup(ref showOnStart, mShowOnStartStrings, null, GUILayout.ExpandWidth(false)))
                {
                    paramsTrav.Field("ShowOnStart").SetValue(showOnStart);
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(UnityModManager.UI.Scale(5));

            // Window size box
            GUILayout.BeginVertical("box");
            GUILayout.Label("Window size", UnityModManager.UI.bold, GUILayout.ExpandWidth(false));

            // Resolution Presets
            GUILayout.BeginHorizontal();
            GUILayout.Label("Presets: ", GUILayout.ExpandWidth(false));
            if (GUILayout.Button("Default (1708x1122)", UnityModManager.UI.button, GUILayout.ExpandWidth(false)))
            {
                expectedWindowSize.x = 1708;
                expectedWindowSize.y = 1122;
                textBuffers[1] = "1708";
                textBuffers[2] = "1122";
            }
            if (GUILayout.Button("1080p (1920x1080)", UnityModManager.UI.button, GUILayout.ExpandWidth(false)))
            {
                expectedWindowSize.x = Mathf.Min(Screen.width, 1920);
                expectedWindowSize.y = Mathf.Min(Screen.height, 1080);
                textBuffers[1] = ((int)expectedWindowSize.x).ToString();
                textBuffers[2] = ((int)expectedWindowSize.y).ToString();
            }
            if (GUILayout.Button("2K (2560x1440)", UnityModManager.UI.button, GUILayout.ExpandWidth(false)))
            {
                expectedWindowSize.x = Mathf.Min(Screen.width, 2560);
                expectedWindowSize.y = Mathf.Min(Screen.height, 1440);
                textBuffers[1] = ((int)expectedWindowSize.x).ToString();
                textBuffers[2] = ((int)expectedWindowSize.y).ToString();
            }
            if (GUILayout.Button("Full Display", UnityModManager.UI.button, GUILayout.ExpandWidth(false)))
            {
                expectedWindowSize.x = Screen.width;
                expectedWindowSize.y = Screen.height;
                textBuffers[1] = Screen.width.ToString();
                textBuffers[2] = Screen.height.ToString();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(UnityModManager.UI.Scale(5));

            // Width slider
            expectedWindowSize.x = RenderSmoothSlider(
                1,
                "Width ",
                expectedWindowSize.x,
                Mathf.Min(Screen.width, 960),
                Screen.width,
                20f,
                "{0:0}",
                "px",
                300
            );

            // Height slider
            expectedWindowSize.y = RenderSmoothSlider(
                2,
                "Height",
                expectedWindowSize.y,
                Mathf.Min(Screen.height, 720),
                Screen.height,
                20f,
                "{0:0}",
                "px",
                300
            );

            mExpectedWindowSizeTrav.SetValue(expectedWindowSize);

            if (GUILayout.Button("Apply Window Size", UnityModManager.UI.button, GUILayout.ExpandWidth(false)))
            {
                windowSize.x = (int)expectedWindowSize.x;
                windowSize.y = (int)expectedWindowSize.y;
                mWindowSizeTrav.SetValue(windowSize);
                traverse.Method("CalculateWindowPos").GetValue();
                paramsTrav.Field("WindowWidth").SetValue((float)windowSize.x);
                paramsTrav.Field("WindowHeight").SetValue((float)windowSize.y);
            }
            GUILayout.EndVertical();

            GUILayout.Space(UnityModManager.UI.Scale(5));

            // UI Scale and Font box
            GUILayout.BeginVertical("box");
            GUILayout.Label("UI", UnityModManager.UI.bold, GUILayout.ExpandWidth(false));

            if (mOSfonts != null && mOSfonts.Length > 0)
            {
                GUILayout.Label("Font in use: " + HostFonts.InUse);
                GUILayout.Label("Selected font:", GUILayout.ExpandWidth(false));
                UnityModManager.UI.PopupToggleGroup(ref selectedFont, mOSfonts, null, GUI.skin.button, GUILayout.Width(UnityModManager.UI.Scale(250)));
                mSelectedFontTrav.SetValue(selectedFont);
            }

            GUILayout.Space(UnityModManager.UI.Scale(5));

            // Scale Presets
            GUILayout.BeginHorizontal();
            GUILayout.Label("Scale Presets: ", GUILayout.ExpandWidth(false));
            float[] presets = new float[] { 1.0f, 1.25f, 1.42f, 1.50f, 1.75f, 2.0f };
            foreach (var p in presets)
            {
                if (GUILayout.Button($"{p * 100:0}%", UnityModManager.UI.button, GUILayout.ExpandWidth(false)))
                {
                    expectedUIScale = p;
                    textBuffers[3] = p.ToString("0.00");
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(UnityModManager.UI.Scale(5));

            // Scale slider
            expectedUIScale = RenderSmoothSlider(
                3,
                "Scale ",
                expectedUIScale,
                0.5f,
                5.0f,
                0.05f,
                "{0:0.00}",
                "",
                300
            );

            mExpectedUIScaleTrav.SetValue(expectedUIScale);

            string savedFont = HostFonts.SavedFont;
            string chosenFont = (mOSfonts != null && selectedFont >= 0 && selectedFont < mOSfonts.Length) ? mOSfonts[selectedFont] : savedFont;

            // Always one label: adding or removing controls between events breaks IMGUI layout.
            GUILayout.Label(ApplyStatus(chosenFont, savedFont, HostFonts.InUse, HostFonts.HasFailed(chosenFont), uiScale != expectedUIScale));

            if (GUILayout.Button("Apply UI Scale & Font", UnityModManager.UI.button, GUILayout.ExpandWidth(false)))
            {
                bool fontReady = HostFonts.TryLoad(chosenFont);
                string newFont = fontReady ? chosenFont : savedFont;
                if (uiScale != expectedUIScale || newFont != savedFont)
                {
                    mUIScaleChangedTrav.SetValue(true);
                    mUIScaleTrav.SetValue(expectedUIScale);
                    paramsTrav.Field("UIScale").SetValue(expectedUIScale);
                    HostFonts.SavedFont = newFont;
                }
                if (fontReady)
                {
                    Main.ModEntry.Logger.Log($"Applied UMM font: {newFont}, scale {expectedUIScale:0.00}");
                }
                else
                {
                    Main.ModEntry.Logger.Error($"Apply did not change the UMM font to {chosenFont}. Keeping {newFont}, scale {expectedUIScale:0.00}");
                }
            }
            GUILayout.EndVertical();

            GUILayout.Space(UnityModManager.UI.Scale(5));

            // Mod Hotkeys box
            GUILayout.BeginVertical("box");
            GUILayout.Label("Mods Hotkeys", UnityModManager.UI.bold, GUILayout.ExpandWidth(false));
            var mods = UnityModManager.modEntries;
            if (mods != null)
            {
                for (int i = 0, c = mods.Count; i < c; i++)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"{mods[i].Info.DisplayName}", GUILayout.Width(UnityModManager.UI.Scale(250)));
                    UnityModManager.UI.DrawKeybindingSmart(mods[i].Hotkey, "Hotkey", null, GUILayout.ExpandWidth(false));
                    GUILayout.EndHorizontal();
                    GUILayout.Space(UnityModManager.UI.Scale(5));
                }
            }
            GUILayout.EndVertical();

            GUILayout.EndVertical(); // outer box
            GUILayout.EndScrollView();
        }

        private static float RenderSmoothSlider(
            int sliderId,
            string label,
            float value,
            float min,
            float max,
            float step,
            string format,
            string unit,
            int baseWidth)
        {
            int trackWidth = UnityModManager.UI.Scale(baseWidth);
            int trackHeight = UnityModManager.UI.Scale(22);
            int thumbWidth = UnityModManager.UI.Scale(28);
            int thumbHeight = UnityModManager.UI.Scale(24);
            int btnWidth = UnityModManager.UI.Scale(32);
            int labelWidth = UnityModManager.UI.Scale(60);
            int inputWidth = UnityModManager.UI.Scale(70);

            GUILayout.BeginHorizontal();

            // Label
            GUILayout.Label(label, GUILayout.Width(labelWidth));

            // [-] Step down button
            if (GUILayout.Button("-", UnityModManager.UI.button, GUILayout.Width(btnWidth), GUILayout.Height(trackHeight)))
            {
                value = Mathf.Max(min, value - step);
                textBuffers[sliderId] = string.Format(format, value);
            }

            // Slider Track Rect
            Rect trackRect = GUILayoutUtility.GetRect(trackWidth, trackHeight, GUILayout.Width(trackWidth), GUILayout.Height(trackHeight));

            int controlID = GUIUtility.GetControlID(sliderId * 1000 + 555, FocusType.Passive, trackRect);
            Event e = Event.current;

            if (e != null)
            {
                Rect hitRect = new Rect(trackRect.x, trackRect.y - UnityModManager.UI.Scale(8), trackRect.width, trackRect.height + UnityModManager.UI.Scale(16));

                EventType evtType = e.GetTypeForControl(controlID);
                if (activeSliderId == sliderId)
                {
                    if (e.type == EventType.MouseDrag || e.rawType == EventType.MouseDrag)
                    {
                        evtType = EventType.MouseDrag;
                    }
                    else if (e.type == EventType.MouseUp || e.rawType == EventType.MouseUp)
                    {
                        evtType = EventType.MouseUp;
                    }
                }

                switch (evtType)
                {
                    case EventType.MouseDown:
                        if (e.button == 0 && hitRect.Contains(e.mousePosition))
                        {
                            GUIUtility.hotControl = controlID;
                            activeSliderId = sliderId;
                            float usableWidth = Mathf.Max(1f, trackRect.width);
                            float pct = Mathf.Clamp01((e.mousePosition.x - trackRect.x) / usableWidth);
                            value = min + pct * (max - min);
                            textBuffers[sliderId] = string.Format(format, value);
                            GUI.changed = true;
                            e.Use();
                        }
                        break;

                    case EventType.MouseDrag:
                        if (GUIUtility.hotControl == controlID || activeSliderId == sliderId)
                        {
                            float usableWidth = Mathf.Max(1f, trackRect.width);
                            float pct = Mathf.Clamp01((e.mousePosition.x - trackRect.x) / usableWidth);
                            value = min + pct * (max - min);
                            textBuffers[sliderId] = string.Format(format, value);
                            GUI.changed = true;
                            e.Use();
                        }
                        break;

                    case EventType.MouseUp:
                        if (GUIUtility.hotControl == controlID || activeSliderId == sliderId)
                        {
                            GUIUtility.hotControl = 0;
                            activeSliderId = -1;
                            e.Use();
                        }
                        break;

                    case EventType.Repaint:
                        try
                        {
                            if (activeSliderId == sliderId)
                            {
                                if (Input.GetMouseButton(0))
                                {
                                    float usableWidth = Mathf.Max(1f, trackRect.width);
                                    float pct = Mathf.Clamp01((e.mousePosition.x - trackRect.x) / usableWidth);
                                    value = min + pct * (max - min);
                                    textBuffers[sliderId] = string.Format(format, value);
                                }
                                else
                                {
                                    activeSliderId = -1;
                                    if (GUIUtility.hotControl == controlID)
                                    {
                                        GUIUtility.hotControl = 0;
                                    }
                                }
                            }
                        }
                        catch {}
                        break;
                }
            }

            // Render Slider Track
            GUI.Box(trackRect, GUIContent.none, GUI.skin.horizontalSlider);

            // Render Thumb
            float norm = Mathf.Clamp01((value - min) / (max - min));
            float thumbX = trackRect.x + norm * (trackRect.width - thumbWidth);
            float thumbY = trackRect.y + (trackRect.height - thumbHeight) / 2f;
            Rect thumbRect = new Rect(thumbX, thumbY, thumbWidth, thumbHeight);
            GUI.Box(thumbRect, GUIContent.none, GUI.skin.horizontalSliderThumb);

            // [+] Step up button
            if (GUILayout.Button("+", UnityModManager.UI.button, GUILayout.Width(btnWidth), GUILayout.Height(trackHeight)))
            {
                value = Mathf.Min(max, value + step);
                textBuffers[sliderId] = string.Format(format, value);
            }

            GUILayout.Space(UnityModManager.UI.Scale(6));

            // Direct text input
            if (!textBuffers.TryGetValue(sliderId, out var currentText))
            {
                currentText = string.Format(format, value);
                textBuffers[sliderId] = currentText;
            }

            string newText = GUILayout.TextField(currentText, GUILayout.Width(inputWidth), GUILayout.Height(trackHeight));
            if (newText != currentText)
            {
                textBuffers[sliderId] = newText;
                if (float.TryParse(newText, out float parsedVal))
                {
                    value = Mathf.Clamp(parsedVal, min, max);
                }
            }
            else if (activeSliderId == sliderId)
            {
                textBuffers[sliderId] = string.Format(format, value);
            }

            if (!string.IsNullOrEmpty(unit))
            {
                GUILayout.Label(unit, GUILayout.ExpandWidth(false));
            }

            GUILayout.EndHorizontal();

            return value;
        }
    }
}
