using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AkkuSaver
{
    /// <summary>
    /// Strenger, modellbezogener Zugriff auf die optionale Clevo/Insyde-FlexiCharger-Schnittstelle.
    /// Es werden nur kompatible TERRA-Modelle an diesen Controller weitergereicht und die Leseantwort
    /// muss gültige Schwellen enthalten, bevor die Oberfläche Änderungen anbietet.
    /// </summary>
    internal sealed class ClevoDchuChargeController : IChargeController, IChargeControllerInfo
    {
        private const int ReadFlexiChargerCommand = 119;
        private const int WriteFlexiChargerCommand = 118;
        private readonly string _device;
        private readonly object _gate = new object();

        public ClevoDchuChargeController(string device) { _device = device; }
        public string DeviceName { get { return _device; } }
        public string DisplayName { get { return _device + " · TERRA/Clevo"; } }
        public ChargeUiKind UiKind { get { return ChargeUiKind.Thresholds; } }
        public string PersistenceNote { get { return "TERRA 1517 real getestet: Laden bei 79 % und Stopp bei 81 % bestätigt; Werte bleiben nach App-Neustarts erhalten."; } }
        public string LimitLabel { get { return "FlexiCharger"; } }

        public BiosState ReadState()
        {
            lock (_gate)
            {
                int raw = InsydeDchuApi.ReadInteger(ReadFlexiChargerCommand);
                uint value = unchecked((uint)raw);
                int enabledRaw = (int)(value & 0xFFu);
                int start = (int)((value >> 8) & 0xFFu);
                int stop = (int)((value >> 16) & 0xFFu);

                // Ein leerer/unerwarteter DCHU-Reply ist kein Nachweis für FlexiCharger.
                // Insbesondere werden keine Standardwerte eingesetzt, um eine Funktion vorzutäuschen.
                if (enabledRaw > 1 || start < 40 || start > 99 || stop < 50 || stop > 100 || start >= stop)
                {
                    throw new BiosException(
                        "Die Insyde-DCHU-Schnittstelle antwortet, meldet aber keine gültigen FlexiCharger-Schwellen. " +
                        "Dieses Modell wird daher nicht als kompatibel eingestuft.");
                }

                BiosState state = new BiosState();
                state.Mode = enabledRaw == 1 ? "Custom" : "Standard";
                state.Start = start;
                state.Stop = stop;
                state.StartMin = 40;
                state.StartMax = 99;
                state.StopMin = 50;
                state.StopMax = 100;
                state.CustomSupported = true;
                state.UiKind = ChargeUiKind.Thresholds;
                state.LimitActive = enabledRaw == 1;
                state.ReadOnly = false;
                state.LimitLabel = LimitLabel;
                state.PersistenceNote = PersistenceNote;
                return state;
            }
        }

        public BiosState ApplyCustom(int start, int stop)
        {
            if (start < 40 || start > 99 || stop < 50 || stop > 100 || start >= stop)
                throw new BiosException("FlexiCharger erwartet Start 40–99 %, Stopp 50–100 % und Start kleiner als Stopp.");

            lock (_gate)
            {
                BiosState original = ReadState();
                try
                {
                    WriteThresholds(start, stop);
                    WriteEnabled(true);
                    BiosState result = ReadState();
                    if (!result.LimitActive || result.Start != start || result.Stop != stop)
                        throw new BiosException("Die TERRA-Firmware hat die FlexiCharger-Werte nicht bestätigt.");
                    return result;
                }
                catch (Exception ex)
                {
                    TryRestore(original);
                    if (ex is BiosException) throw;
                    throw new BiosException("Fehler beim Zugriff auf den Insyde-FlexiCharger: " + ex.Message, ex);
                }
            }
        }

        public BiosState ApplyStandard()
        {
            lock (_gate)
            {
                BiosState original = ReadState();
                try
                {
                    WriteEnabled(false);
                    BiosState result = ReadState();
                    if (result.LimitActive)
                        throw new BiosException("Die TERRA-Firmware hat das Abschalten des FlexiChargers nicht bestätigt.");
                    return result;
                }
                catch (Exception ex)
                {
                    TryRestore(original);
                    if (ex is BiosException) throw;
                    throw new BiosException("Fehler beim Zugriff auf den Insyde-FlexiCharger: " + ex.Message, ex);
                }
            }
        }

        private static void WriteThresholds(int start, int stop)
        {
            // Insyde DCHU command 118: 0x06000000 | stop<<8 | start (little-endian bytes).
            InsydeDchuApi.Write(WriteFlexiChargerCommand, new byte[] { (byte)start, (byte)stop, 0, 6 });
        }

        private static void WriteEnabled(bool enabled)
        {
            // Command 118, subcommand 5: byte 0 is FlexiCharger enable (1) / disable (0).
            InsydeDchuApi.Write(WriteFlexiChargerCommand, new byte[] { (byte)(enabled ? 1 : 0), 0, 0, 5 });
        }

        private static void TryRestore(BiosState original)
        {
            try
            {
                WriteThresholds(original.Start, original.Stop);
                WriteEnabled(original.LimitActive);
            }
            catch
            {
                // Rollback is best effort; the original failure remains the useful error.
            }
        }
    }

    /// <summary>Late-bound access to the OEM-supplied InsydeDCHU.dll; never bundles that vendor DLL.</summary>
    internal static class InsydeDchuApi
    {
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate int GetIntegerDelegate(int command, ref int data);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate int SetDataDelegate(int command, [In] byte[] buffer, int length);

        private static readonly object Gate = new object();
        private static IntPtr _module;
        private static GetIntegerDelegate _getInteger;
        private static SetDataDelegate _setData;
        private static string _loadedPath;

        public static int ReadInteger(int command)
        {
            lock (Gate)
            {
                EnsureLoaded();
                int data = 0;
                int result = _getInteger(command, ref data);
                if (result != 0 && data == 0)
                    throw new BiosException("InsydeDCHU konnte den Leseaufruf nicht ausführen (Code " + result + ").");
                return data;
            }
        }

        public static void Write(int command, byte[] payload)
        {
            lock (Gate)
            {
                EnsureLoaded();
                // DCHU-Versionen unterscheiden sich bei der Bedeutung des Rückgabecodes.
                // Der Controller verlässt sich deshalb ausschließlich auf das anschließende Read-back.
                _setData(command, payload, payload.Length);
            }
        }

        private static void EnsureLoaded()
        {
            if (_getInteger != null && _setData != null) return;

            List<string> candidates = GetCandidateDllPaths();
            string lastError = string.Empty;
            foreach (string path in candidates)
            {
                IntPtr module = NativeLibraryMethods.LoadLibrary(path);
                if (module == IntPtr.Zero)
                {
                    lastError = "Win32-Fehler " + Marshal.GetLastWin32Error();
                    continue;
                }

                IntPtr getProc = NativeLibraryMethods.GetProcAddress(module, "GetDCHU_Data_Integer");
                IntPtr setProc = NativeLibraryMethods.GetProcAddress(module, "SetDCHU_Data");
                if (getProc == IntPtr.Zero || setProc == IntPtr.Zero)
                {
                    NativeLibraryMethods.FreeLibrary(module);
                    lastError = "Die DLL besitzt nicht die erwarteten DCHU-Funktionen.";
                    continue;
                }

                _module = module;
                _loadedPath = path;
                _getInteger = (GetIntegerDelegate)Marshal.GetDelegateForFunctionPointer(getProc, typeof(GetIntegerDelegate));
                _setData = (SetDataDelegate)Marshal.GetDelegateForFunctionPointer(setProc, typeof(SetDataDelegate));
                return;
            }

            throw new BiosException(
                "Die OEM-DLL InsydeDCHU.dll wurde nicht in einem geschützten TERRA/Clevo-Control-Center-Ordner gefunden. " +
                "Bitte das offizielle Control Center prüfen. " + lastError);
        }

        private static List<string> GetCandidateDllPaths()
        {
            List<string> result = new List<string>();
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);

            AddTrustedFolder(result, programFiles, programFiles, programFilesX86, systemDirectory);
            AddTrustedFolder(result, programFilesX86, programFiles, programFilesX86, systemDirectory);
            AddTrustedFolder(result, systemDirectory, programFiles, programFilesX86, systemDirectory);

            AddKnownFolders(result, programFiles, programFilesX86, systemDirectory);
            AddRegisteredInstallFolders(result, RegistryView.Registry64, programFiles, programFilesX86, systemDirectory);
            AddRegisteredInstallFolders(result, RegistryView.Registry32, programFiles, programFilesX86, systemDirectory);
            return result;
        }

        private static void AddKnownFolders(List<string> result, string programFiles, string programFilesX86, string systemDirectory)
        {
            string[] roots = new string[] { programFiles, programFilesX86 };
            string[] suffixes = new string[]
            {
                @"OEM\Control Center", @"Clevo\Control Center", @"TERRA\Control Center",
                @"WORTMANN\Control Center", @"Control Center", @"ControlCenter", @"ControlCenter\DCHU"
            };
            foreach (string root in roots)
            {
                if (string.IsNullOrEmpty(root)) continue;
                foreach (string suffix in suffixes)
                    AddTrustedFolder(result, Path.Combine(root, suffix), programFiles, programFilesX86, systemDirectory);
            }
        }

        private static void AddRegisteredInstallFolders(List<string> result, RegistryView view,
            string programFiles, string programFilesX86, string systemDirectory)
        {
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (RegistryKey uninstall = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                {
                    if (uninstall == null) return;
                    foreach (string subName in uninstall.GetSubKeyNames())
                    {
                        using (RegistryKey app = uninstall.OpenSubKey(subName))
                        {
                            if (app == null) continue;
                            string displayName = Convert.ToString(app.GetValue("DisplayName")) ?? string.Empty;
                            if (displayName.IndexOf("Clevo", StringComparison.OrdinalIgnoreCase) < 0 &&
                                displayName.IndexOf("Control Center", StringComparison.OrdinalIgnoreCase) < 0 &&
                                displayName.IndexOf("TERRA", StringComparison.OrdinalIgnoreCase) < 0)
                                continue;

                            string install = Convert.ToString(app.GetValue("InstallLocation")) ?? string.Empty;
                            if (!string.IsNullOrEmpty(install))
                                AddTrustedFolder(result, install, programFiles, programFilesX86, systemDirectory);

                            string icon = Convert.ToString(app.GetValue("DisplayIcon")) ?? string.Empty;
                            int comma = icon.IndexOf(',');
                            if (comma >= 0) icon = icon.Substring(0, comma);
                            icon = icon.Trim().Trim('"');
                            if (File.Exists(icon))
                                AddTrustedFolder(result, Path.GetDirectoryName(icon), programFiles, programFilesX86, systemDirectory);
                        }
                    }
                }
            }
            catch
            {
                // Fehlende oder nicht lesbare Uninstall-Registry ist kein Grund für einen Schreibversuch.
            }
        }

        private static void AddTrustedFolder(List<string> result, string folder,
            string programFiles, string programFilesX86, string systemDirectory)
        {
            if (string.IsNullOrEmpty(folder)) return;
            try
            {
                string fullFolder = Path.GetFullPath(folder);
                if (!IsUnderRoot(fullFolder, programFiles) && !IsUnderRoot(fullFolder, programFilesX86) &&
                    !IsUnderRoot(fullFolder, systemDirectory)) return;
                string dll = Path.Combine(fullFolder, "InsydeDCHU.dll");
                if (File.Exists(dll) && !result.Contains(dll)) result.Add(dll);
                string bin = Path.Combine(fullFolder, "bin", "InsydeDCHU.dll");
                if (File.Exists(bin) && !result.Contains(bin)) result.Add(bin);
            }
            catch { }
        }

        private static bool IsUnderRoot(string path, string root)
        {
            if (string.IsNullOrEmpty(root)) return false;
            try
            {
                string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string fullPath = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                return fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static class NativeLibraryMethods
        {
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            internal static extern IntPtr LoadLibrary(string path);

            [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
            internal static extern IntPtr GetProcAddress(IntPtr module, string name);

            [DllImport("kernel32.dll", SetLastError = true)]
            internal static extern bool FreeLibrary(IntPtr module);
        }
    }
}
