using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows.Forms;

namespace WakeMouse
{
    internal enum MotionKind
    {
        Circle = 0,
        Micro = 1
    }

    internal enum ThemeMode
    {
        System = 0,
        Light = 1,
        Dark = 2
    }

    internal enum DurationMode
    {
        Unlimited = 0,
        Timed = 1
    }

    internal enum AfterStopAction
    {
        StopToMain = 0,
        StopAndExit = 1
    }

    internal enum MouseButtonsMode
    {
        Off = 0,
        Any = 1,
        Custom = 2
    }

    [Flags]
    internal enum MouseButtonFlags
    {
        None = 0,
        Left = 1,
        Right = 2,
        Middle = 4,
        X1 = 8,
        X2 = 16,
        WheelUp = 32,
        WheelDown = 64,
        All = Left | Right | Middle | X1 | X2 | WheelUp | WheelDown
    }

    internal enum KeyboardExitMode
    {
        Off = 0,
        Any = 1,
        Specific = 2
    }

    internal enum ConfirmMode
    {
        Immediate = 0,
        Hold = 1,
        DoublePress = 2
    }

    [Flags]
    internal enum KeyModifiers
    {
        None = 0,
        Control = 1,
        Alt = 2,
        Shift = 4
    }

    internal enum BarPosition
    {
        TopCenter = 0,
        BottomCenter = 1,
        TopLeft = 2,
        TopRight = 3,
        BottomLeft = 4,
        BottomRight = 5
    }

    internal enum TemplateId
    {
        Standard = 0,
        IdleGuard = 1,
        Quiet = 2,
        Demo = 3
    }

    /// <summary>A recorded keyboard chord. KeyCode is a Win32 virtual-key code.</summary>
    [DataContract]
    internal sealed class KeyBinding : IEquatable<KeyBinding>
    {
        [DataMember(Order = 1)] public int KeyCode;
        [DataMember(Order = 2)] public KeyModifiers Modifiers;
        [DataMember(Order = 3)] public string KeyName;

        public KeyBinding()
        {
        }

        public KeyBinding(int keyCode, KeyModifiers modifiers)
        {
            KeyCode = keyCode;
            Modifiers = modifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift);
            KeyName = KeyText.Describe(keyCode);
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            KeyCode = 0;
            Modifiers = KeyModifiers.None;
            KeyName = null;
        }

        public void Normalize()
        {
            Modifiers &= (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift);
            KeyName = KeyText.Describe(KeyCode);
        }

        public bool IsValid()
        {
            return KeyCode > 0 && KeyCode <= 254 && !KeyText.IsModifierVirtualKey(KeyCode);
        }

        public bool Equals(KeyBinding other)
        {
            if (ReferenceEquals(other, null)) return false;
            return KeyCode == other.KeyCode && Modifiers == other.Modifiers;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as KeyBinding);
        }

        public override int GetHashCode()
        {
            return KeyCode * 31 + (int)Modifiers;
        }

        public override string ToString()
        {
            List<string> parts = new List<string>();
            if ((Modifiers & KeyModifiers.Control) != 0) parts.Add("Ctrl");
            if ((Modifiers & KeyModifiers.Alt) != 0) parts.Add("Alt");
            if ((Modifiers & KeyModifiers.Shift) != 0) parts.Add("Shift");
            parts.Add(KeyText.Describe(KeyCode));
            return string.Join("+", parts.ToArray());
        }

        public static KeyBinding AdjustDefault()
        {
            return new KeyBinding((int)Keys.F8, KeyModifiers.None);
        }

        public static KeyBinding StopDefault()
        {
            return new KeyBinding((int)Keys.Q, KeyModifiers.Control | KeyModifiers.Alt);
        }

        public static KeyModifiers ModifiersFromKeys(Keys keys)
        {
            KeyModifiers result = KeyModifiers.None;
            if ((keys & Keys.Control) == Keys.Control) result |= KeyModifiers.Control;
            if ((keys & Keys.Alt) == Keys.Alt) result |= KeyModifiers.Alt;
            if ((keys & Keys.Shift) == Keys.Shift) result |= KeyModifiers.Shift;
            return result;
        }
    }

    internal static class KeyText
    {
        private static readonly KeysConverter Converter = new KeysConverter();

        public static bool IsModifierVirtualKey(int vk)
        {
            return vk == 0x10 || vk == 0x11 || vk == 0x12 ||
                (vk >= 0xA0 && vk <= 0xA5) || vk == 0x5B || vk == 0x5C;
        }

        public static bool IsModifierKey(Keys key)
        {
            switch (key)
            {
                case Keys.Shift:
                case Keys.ShiftKey:
                case Keys.LShiftKey:
                case Keys.RShiftKey:
                case Keys.Control:
                case Keys.ControlKey:
                case Keys.LControlKey:
                case Keys.RControlKey:
                case Keys.Alt:
                case Keys.Menu:
                case Keys.LMenu:
                case Keys.RMenu:
                case Keys.LWin:
                case Keys.RWin:
                    return true;
                default:
                    return false;
            }
        }

        public static string Describe(int vk)
        {
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x70 + 1).ToString(CultureInfo.InvariantCulture);
            switch (vk)
            {
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x13: return "Pause";
                case 0x14: return "CapsLock";
                case 0x1B: return "Esc";
                case 0x20: return "空格";
                case 0x21: return "PageUp";
                case 0x22: return "PageDown";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "←";
                case 0x26: return "↑";
                case 0x27: return "→";
                case 0x28: return "↓";
                case 0x2C: return "PrintScreen";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0xBA: return ";";
                case 0xBB: return "=";
                case 0xBC: return ",";
                case 0xBD: return "-";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xC0: return "`";
                case 0xDB: return "[";
                case 0xDC: return "\\";
                case 0xDD: return "]";
                case 0xDE: return "'";
            }
            try
            {
                string text = Converter.ConvertToString((Keys)vk);
                if (!string.IsNullOrEmpty(text)) return text;
            }
            catch (Exception) { }
            return "Key " + vk.ToString(CultureInfo.InvariantCulture);
        }
    }

    [DataContract]
    internal static class TimeText
    {
        /// <summary>Human-readable compact duration, e.g. "5 分钟", "1 小时 30 分钟", "45 秒".</summary>
        public static string Compact(int seconds)
        {
            long total = Math.Max(0L, (long)seconds);
            long days = total / 86400;
            if (days > 0)
            {
                long remainingHours = (total % 86400) / 3600;
                return days.ToString(CultureInfo.InvariantCulture) + " 天" +
                    (remainingHours > 0 ? " " + remainingHours.ToString(CultureInfo.InvariantCulture) + " 小时" : "");
            }
            long hours = total / 3600;
            long minutes = (total % 3600) / 60;
            long secs = total % 60;
            if (hours > 0)
            {
                return hours.ToString(CultureInfo.InvariantCulture) + " 小时" +
                    (minutes > 0 ? " " + minutes.ToString(CultureInfo.InvariantCulture) + " 分钟" : "");
            }
            if (minutes > 0)
            {
                return minutes.ToString(CultureInfo.InvariantCulture) + " 分钟" +
                    (secs > 0 ? " " + secs.ToString(CultureInfo.InvariantCulture) + " 秒" : "");
            }
            return total.ToString(CultureInfo.InvariantCulture) + " 秒";
        }
    }

    internal sealed class AppSettings
    {
        public const int MinRadiusDips = 20;
        public const int MaxRadiusDips = 300;
        public const int DefaultRadiusDips = 90;
        public const double MinPeriodSeconds = 1.0;
        public const double MaxPeriodSeconds = 12.0;
        public const double DefaultPeriodSeconds = 2.8;
        public const int MinMicroRadius = 2;
        public const int MaxMicroRadius = 20;
        public const int DefaultMicroRadius = 6;
        public const double MinMicroPeriod = 0.6;
        public const double MaxMicroPeriod = 6.0;
        public const double DefaultMicroPeriod = 1.8;
        public const int MaxKeyExits = 8;
        public const int MinDurationSeconds = 1;
        public const int MaxDurationSeconds = int.MaxValue;

        // Motion
        [DataMember] public MotionKind Motion;
        [DataMember] public int RadiusDips;
        [DataMember] public double PeriodSeconds;
        [DataMember] public int MicroRadiusDips;
        [DataMember] public double MicroPeriodSeconds;
        [DataMember] public bool Clockwise;

        // Session timing
        [DataMember] public int CountdownSeconds;
        [DataMember] public DurationMode DurationKind;
        [DataMember] public int DurationSeconds;
        [DataMember] public AfterStopAction StopAction;
        [DataMember] public bool CompletionSound;

        // Exit rules (manual runs only)
        [DataMember] public bool MouseMoveExitEnabled;
        [DataMember] public int MouseMoveThresholdPx;
        [DataMember] public MouseButtonsMode MouseButtonsRule;
        [DataMember] public MouseButtonFlags MouseButtons;
        [DataMember] public KeyboardExitMode KeyboardRule;
        [DataMember] public bool AnyKeyIncludeModifiers;
        [DataMember] public List<KeyBinding> KeyExits;
        [DataMember] public ConfirmMode Confirm;

        // Idle guard, HUD and control
        [DataMember] public bool IdleGuardEnabled;
        [DataMember] public int IdleStartSeconds;
        [DataMember] public bool FloatingBarVisible;
        [DataMember] public int FloatingBarOpacity;
        [DataMember] public BarPosition BarPlacement;
        [DataMember] public ThemeMode Theme;
        [DataMember] public KeyBinding AdjustHotkey;
        [DataMember] public KeyBinding StopHotkey;
        [DataMember] public int CapsuleX;
        [DataMember] public int CapsuleY;

        public AppSettings()
        {
            SetDefaults();
        }

        public static AppSettings CreateDefault()
        {
            return new AppSettings();
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            SetDefaults();
        }

        public void SetDefaults()
        {
            Motion = MotionKind.Circle;
            RadiusDips = DefaultRadiusDips;
            PeriodSeconds = DefaultPeriodSeconds;
            MicroRadiusDips = DefaultMicroRadius;
            MicroPeriodSeconds = DefaultMicroPeriod;
            Clockwise = true;
            CountdownSeconds = 3;
            DurationKind = DurationMode.Unlimited;
            DurationSeconds = 600;
            StopAction = AfterStopAction.StopToMain;
            CompletionSound = false;
            MouseMoveExitEnabled = true;
            MouseMoveThresholdPx = 4;
            MouseButtonsRule = MouseButtonsMode.Any;
            MouseButtons = MouseButtonFlags.All;
            KeyboardRule = KeyboardExitMode.Any;
            AnyKeyIncludeModifiers = true;
            KeyExits = new List<KeyBinding>();
            Confirm = ConfirmMode.Immediate;
            IdleGuardEnabled = false;
            IdleStartSeconds = 30;
            FloatingBarVisible = true;
            FloatingBarOpacity = 94;
            BarPlacement = BarPosition.TopCenter;
            Theme = ThemeMode.System;
            AdjustHotkey = KeyBinding.AdjustDefault();
            StopHotkey = KeyBinding.StopDefault();
            CapsuleX = int.MinValue;
            CapsuleY = int.MinValue;
        }

        public int ActiveRadiusDips { get { return Motion == MotionKind.Micro ? MicroRadiusDips : RadiusDips; } }
        public double ActivePeriodSeconds { get { return Motion == MotionKind.Micro ? MicroPeriodSeconds : PeriodSeconds; } }
        public bool IsTimed { get { return DurationKind == DurationMode.Timed; } }

        public AppSettings Clone()
        {
            AppSettings copy = new AppSettings();
            copy.CopyFrom(this);
            return copy;
        }

        public void CopyFrom(AppSettings other)
        {
            if (other == null) return;
            Motion = other.Motion;
            RadiusDips = other.RadiusDips;
            PeriodSeconds = other.PeriodSeconds;
            MicroRadiusDips = other.MicroRadiusDips;
            MicroPeriodSeconds = other.MicroPeriodSeconds;
            Clockwise = other.Clockwise;
            CountdownSeconds = other.CountdownSeconds;
            DurationKind = other.DurationKind;
            DurationSeconds = other.DurationSeconds;
            StopAction = other.StopAction;
            CompletionSound = other.CompletionSound;
            MouseMoveExitEnabled = other.MouseMoveExitEnabled;
            MouseMoveThresholdPx = other.MouseMoveThresholdPx;
            MouseButtonsRule = other.MouseButtonsRule;
            MouseButtons = other.MouseButtons;
            KeyboardRule = other.KeyboardRule;
            AnyKeyIncludeModifiers = other.AnyKeyIncludeModifiers;
            KeyExits = new List<KeyBinding>();
            if (other.KeyExits != null)
            {
                foreach (KeyBinding binding in other.KeyExits)
                {
                    if (binding != null) KeyExits.Add(new KeyBinding(binding.KeyCode, binding.Modifiers));
                }
            }
            Confirm = other.Confirm;
            IdleGuardEnabled = other.IdleGuardEnabled;
            IdleStartSeconds = other.IdleStartSeconds;
            FloatingBarVisible = other.FloatingBarVisible;
            FloatingBarOpacity = other.FloatingBarOpacity;
            BarPlacement = other.BarPlacement;
            Theme = other.Theme;
            AdjustHotkey = other.AdjustHotkey == null ? KeyBinding.AdjustDefault() : new KeyBinding(other.AdjustHotkey.KeyCode, other.AdjustHotkey.Modifiers);
            StopHotkey = other.StopHotkey == null ? KeyBinding.StopDefault() : new KeyBinding(other.StopHotkey.KeyCode, other.StopHotkey.Modifiers);
            CapsuleX = other.CapsuleX;
            CapsuleY = other.CapsuleY;
        }

        public void Normalize()
        {
            if (!Enum.IsDefined(typeof(MotionKind), Motion)) Motion = MotionKind.Circle;
            RadiusDips = ClampInt(RadiusDips, MinRadiusDips, MaxRadiusDips);
            PeriodSeconds = ClampDouble(PeriodSeconds, MinPeriodSeconds, MaxPeriodSeconds);
            MicroRadiusDips = ClampInt(MicroRadiusDips, MinMicroRadius, MaxMicroRadius);
            MicroPeriodSeconds = ClampDouble(MicroPeriodSeconds, MinMicroPeriod, MaxMicroPeriod);
            if (CountdownSeconds < 0) CountdownSeconds = 0;
            if (!Enum.IsDefined(typeof(DurationMode), DurationKind)) DurationKind = DurationMode.Unlimited;
            DurationSeconds = ClampInt(DurationSeconds, MinDurationSeconds, MaxDurationSeconds);
            if (!Enum.IsDefined(typeof(AfterStopAction), StopAction)) StopAction = AfterStopAction.StopToMain;
            MouseMoveThresholdPx = ClampInt(MouseMoveThresholdPx, 1, 50);
            if (!Enum.IsDefined(typeof(MouseButtonsMode), MouseButtonsRule)) MouseButtonsRule = MouseButtonsMode.Off;
            MouseButtons = (MouseButtonFlags)((int)MouseButtons & (int)MouseButtonFlags.All);
            if (MouseButtonsRule == MouseButtonsMode.Any) MouseButtons = MouseButtonFlags.All;
            if (MouseButtonsRule == MouseButtonsMode.Custom && MouseButtons == MouseButtonFlags.None) MouseButtonsRule = MouseButtonsMode.Off;
            if (!Enum.IsDefined(typeof(KeyboardExitMode), KeyboardRule)) KeyboardRule = KeyboardExitMode.Off;
            if (!Enum.IsDefined(typeof(ConfirmMode), Confirm)) Confirm = ConfirmMode.Immediate;
            IdleStartSeconds = ClampInt(IdleStartSeconds, 5, 600);
            FloatingBarOpacity = ClampInt(FloatingBarOpacity, 55, 100);
            if (!Enum.IsDefined(typeof(BarPosition), BarPlacement)) BarPlacement = BarPosition.TopCenter;
            if (!Enum.IsDefined(typeof(ThemeMode), Theme)) Theme = ThemeMode.System;
            if (CapsuleX == int.MinValue || CapsuleY == int.MinValue ||
                CapsuleX < -100000 || CapsuleX > 100000 || CapsuleY < -100000 || CapsuleY > 100000)
            {
                CapsuleX = int.MinValue;
                CapsuleY = int.MinValue;
            }

            if (KeyExits == null) KeyExits = new List<KeyBinding>();
            for (int i = KeyExits.Count - 1; i >= 0; i--)
            {
                KeyBinding binding = KeyExits[i];
                if (binding == null) { KeyExits.RemoveAt(i); continue; }
                binding.Normalize();
                if (!binding.IsValid()) KeyExits.RemoveAt(i);
            }
            while (KeyExits.Count > MaxKeyExits) KeyExits.RemoveAt(KeyExits.Count - 1);
            for (int i = KeyExits.Count - 1; i >= 0; i--)
            {
                for (int j = 0; j < i; j++)
                {
                    if (KeyExits[i].Equals(KeyExits[j])) { KeyExits.RemoveAt(i); break; }
                }
            }

            if (AdjustHotkey == null) AdjustHotkey = KeyBinding.AdjustDefault();
            if (StopHotkey == null) StopHotkey = KeyBinding.StopDefault();
            AdjustHotkey.Normalize();
            StopHotkey.Normalize();
            if (!AdjustHotkey.IsValid()) AdjustHotkey = KeyBinding.AdjustDefault();
            if (!StopHotkey.IsValid()) StopHotkey = KeyBinding.StopDefault();
            if (AdjustHotkey.Equals(StopHotkey))
            {
                StopHotkey = KeyBinding.StopDefault();
                if (AdjustHotkey.Equals(StopHotkey))
                {
                    AdjustHotkey = KeyBinding.AdjustDefault();
                    if (AdjustHotkey.Equals(StopHotkey)) StopHotkey = new KeyBinding((int)Keys.F10, KeyModifiers.Control | KeyModifiers.Alt);
                }
            }
        }

        private static int ClampInt(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static double ClampDouble(double value, double min, double max)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return (min + max) / 2.0;
            if (value < min) value = min;
            if (value > max) value = max;
            return Math.Round(value, 1, MidpointRounding.AwayFromZero);
        }
    }

    [DataContract]
    internal sealed class ProfileEntry
    {
        [DataMember] public string Name;
        [DataMember] public AppSettings Settings;

        public ProfileEntry()
        {
        }

        public ProfileEntry(string name, AppSettings settings)
        {
            Name = name;
            Settings = settings == null ? new AppSettings() : settings.Clone();
        }
    }

    [DataContract]
    internal sealed class WakeConfig
    {
        [DataMember] public int Version;
        [DataMember] public AppSettings Settings;
        [DataMember] public List<ProfileEntry> Profiles;

        public WakeConfig()
        {
            Version = 2;
            Settings = new AppSettings();
            Profiles = new List<ProfileEntry>();
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            Version = 2;
            Settings = new AppSettings();
            Profiles = new List<ProfileEntry>();
        }
    }

    internal static class ConfigStore
    {
        public const int CurrentVersion = 2;

        public static string ConfigDirectory
        {
            get
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (string.IsNullOrEmpty(appData)) appData = Path.GetTempPath();
                return Path.Combine(appData, "WakeMouse");
            }
        }

        public static string ConfigPath { get { return Path.Combine(ConfigDirectory, "settings.json"); } }
        public static string FallbackConfigPath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WakeMouse-settings.json"); } }
        public static string LegacyPath { get { return Path.Combine(ConfigDirectory, "..", "OrbitMouse", "settings.ini"); } }

        public static WakeConfig Load()
        {
            try
            {
                string existingPath = File.Exists(ConfigPath) ? ConfigPath : (File.Exists(FallbackConfigPath) ? FallbackConfigPath : null);
                if (existingPath != null)
                {
                    byte[] data = File.ReadAllBytes(existingPath);
                    WakeConfig config = Deserialize<WakeConfig>(data);
                    if (config == null) config = new WakeConfig();
                    NormalizeConfig(config);
                    return config;
                }
            }
            catch (Exception)
            {
                // Fall through to defaults or legacy settings.
            }

            WakeConfig fresh = new WakeConfig();
            TryImportLegacy(fresh.Settings);
            NormalizeConfig(fresh);
            return fresh;
        }

        private static void NormalizeConfig(WakeConfig config)
        {
            config.Version = CurrentVersion;
            if (config.Settings == null) config.Settings = new AppSettings();
            config.Settings.Normalize();
            if (config.Profiles == null) config.Profiles = new List<ProfileEntry>();
            for (int i = config.Profiles.Count - 1; i >= 0; i--)
            {
                ProfileEntry profile = config.Profiles[i];
                if (profile == null || string.IsNullOrWhiteSpace(profile.Name) || profile.Settings == null)
                {
                    config.Profiles.RemoveAt(i);
                    continue;
                }
                profile.Name = profile.Name.Trim();
                profile.Settings.Normalize();
            }
            while (config.Profiles.Count > 40) config.Profiles.RemoveAt(config.Profiles.Count - 1);
        }

        public static void Save(WakeConfig config)
        {
            if (config == null) throw new ArgumentNullException("config");
            NormalizeConfig(config);
            byte[] data = Serialize(config);
            try
            {
                WriteToPath(ConfigPath, data);
            }
            catch (UnauthorizedAccessException)
            {
                WriteToPath(FallbackConfigPath, data);
            }
            catch (IOException)
            {
                WriteToPath(FallbackConfigPath, data);
            }
        }

        private static void WriteToPath(string path, byte[] data)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            string tempPath = path + ".tmp";
            try
            {
                File.WriteAllBytes(tempPath, data);
                if (File.Exists(path)) File.Replace(tempPath, path, null);
                else File.Move(tempPath, path);
            }
            finally
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); }
                catch (Exception) { }
            }
        }

        public static void ExportSettings(AppSettings settings, string path)
        {
            AppSettings copy = settings.Clone();
            copy.Normalize();
            byte[] data = Serialize(copy);
            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllBytes(path, data);
        }

        public static AppSettings ImportSettings(string path)
        {
            byte[] data = File.ReadAllBytes(path);
            AppSettings imported = null;
            try
            {
                imported = Deserialize<AppSettings>(data);
            }
            catch (Exception)
            {
                imported = null;
            }
            if (imported == null)
            {
                WakeConfig config = Deserialize<WakeConfig>(data);
                if (config != null) imported = config.Settings;
            }
            if (imported == null) throw new InvalidDataException("文件中没有可识别的 WakeMouse 设置。");
            imported.Normalize();
            return imported;
        }

        private static byte[] Serialize<T>(T value)
        {
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
            using (MemoryStream stream = new MemoryStream())
            {
                serializer.WriteObject(stream, value);
                return stream.ToArray();
            }
        }

        private static T Deserialize<T>(byte[] data)
        {
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
            using (MemoryStream stream = new MemoryStream(data))
            {
                return (T)serializer.ReadObject(stream);
            }
        }

        private static void TryImportLegacy(AppSettings settings)
        {
            try
            {
                if (!File.Exists(LegacyPath)) return;
                bool inOrbit = false;
                foreach (string rawLine in File.ReadAllLines(LegacyPath, Encoding.UTF8))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                    if (line[0] == '[' && line[line.Length - 1] == ']')
                    {
                        inOrbit = string.Equals(line.Substring(1, line.Length - 2).Trim(), "Orbit", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }
                    if (!inOrbit) continue;
                    int equals = line.IndexOf('=');
                    if (equals <= 0) continue;
                    string key = line.Substring(0, equals).Trim().ToLowerInvariant();
                    string value = line.Substring(equals + 1).Trim();
                    int intValue;
                    double doubleValue;
                    if (key == "radius_dips" && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out intValue))
                    {
                        settings.RadiusDips = intValue;
                    }
                    else if (key == "period_seconds" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out doubleValue))
                    {
                        settings.PeriodSeconds = doubleValue;
                    }
                    else if (key == "countdown_seconds" && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out intValue))
                    {
                        settings.CountdownSeconds = intValue;
                    }
                    else if (key == "direction")
                    {
                        settings.Clockwise = !string.Equals(value, "counterclockwise", StringComparison.OrdinalIgnoreCase);
                    }
                }
                settings.Normalize();
            }
            catch (Exception)
            {
                // A bad legacy file must never stop the new app from starting with defaults.
            }
        }
    }

    internal sealed class TemplateEntry
    {
        public TemplateId Id;
        public string Name;
        public string Tooltip;
    }

    internal static class Templates
    {
        public static List<TemplateEntry> All()
        {
            List<TemplateEntry> list = new List<TemplateEntry>();
            list.Add(new TemplateEntry { Id = TemplateId.Standard, Name = "标准转圈", Tooltip = "经典圆形轨道：半径 90 px、每圈 2.8 秒，移动鼠标、任意键或点击即可停止。" });
            list.Add(new TemplateEntry { Id = TemplateId.IdleGuard, Name = "网页防闲置", Tooltip = "原位微动＋空闲值守：空闲 30 秒后自动开始，鼠标或键盘一动就暂停，再次空闲自动继续。" });
            list.Add(new TemplateEntry { Id = TemplateId.Quiet, Name = "安静挂机", Tooltip = "不响应鼠标移动、鼠标按键和键盘，只保留快捷键停止；适合安静地长时间运行。" });
            list.Add(new TemplateEntry { Id = TemplateId.Demo, Name = "录屏展示", Tooltip = "半径 110 px、每圈 3.2 秒，限时 3 分钟；任意键可结束，适合演示或录制。" });
            return list;
        }

        /// <summary>Applies only motion, timing and exit rules; appearance and hotkeys are preserved.</summary>
        public static void Apply(AppSettings s, TemplateId id)
        {
            s.KeyExits = new List<KeyBinding>();
            s.AnyKeyIncludeModifiers = true;
            s.Confirm = ConfirmMode.Immediate;
            s.KeyboardRule = KeyboardExitMode.Any;
            s.MouseButtonsRule = MouseButtonsMode.Any;
            s.MouseButtons = MouseButtonFlags.All;
            s.MouseMoveExitEnabled = true;
            s.MouseMoveThresholdPx = 4;
            s.StopAction = AfterStopAction.StopToMain;
            s.CompletionSound = false;
            s.IdleGuardEnabled = false;
            s.Clockwise = true;
            switch (id)
            {
                case TemplateId.IdleGuard:
                    s.Motion = MotionKind.Micro;
                    s.MicroRadiusDips = 6;
                    s.MicroPeriodSeconds = 1.8;
                    s.CountdownSeconds = 0;
                    s.DurationKind = DurationMode.Unlimited;
                    s.IdleGuardEnabled = true;
                    s.IdleStartSeconds = 30;
                    break;
                case TemplateId.Quiet:
                    s.Motion = MotionKind.Circle;
                    s.RadiusDips = 80;
                    s.PeriodSeconds = 3.2;
                    s.CountdownSeconds = 2;
                    s.DurationKind = DurationMode.Unlimited;
                    s.MouseMoveExitEnabled = false;
                    s.MouseButtonsRule = MouseButtonsMode.Off;
                    s.KeyboardRule = KeyboardExitMode.Off;
                    break;
                case TemplateId.Demo:
                    s.Motion = MotionKind.Circle;
                    s.RadiusDips = 110;
                    s.PeriodSeconds = 3.2;
                    s.CountdownSeconds = 3;
                    s.DurationKind = DurationMode.Timed;
                    s.DurationSeconds = 180;
                    s.MouseMoveExitEnabled = false;
                    s.MouseButtonsRule = MouseButtonsMode.Off;
                    s.KeyboardRule = KeyboardExitMode.Any;
                    s.CompletionSound = true;
                    break;
                default:
                    s.Motion = MotionKind.Circle;
                    s.RadiusDips = 90;
                    s.PeriodSeconds = 2.8;
                    s.CountdownSeconds = 3;
                    s.DurationKind = DurationMode.Unlimited;
                    break;
            }
            s.Normalize();
        }
    }
}
