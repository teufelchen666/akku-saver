using System;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AkkuSaver
{
    /// <summary>Erkennt nur Schnittstellen, die auf dem konkreten Gerät antworten.</summary>
    public static class ChargeControllerFactory
    {
        public static IChargeController Create()
        {
            string manufacturer;
            string model;
            ReadComputerIdentity(out manufacturer, out model);
            string deviceName = (manufacturer + " " + model).Trim();

            if (manufacturer.IndexOf("Dell", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                try
                {
                    IChargeController dell = new DellChargeController();
                    // Dell wird nur gewählt, wenn das Dell-BIOS-Interface tatsächlich antwortet.
                    dell.ReadState();
                    return dell;
                }
                catch { }
            }

            if (manufacturer.IndexOf("Lenovo", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                // ThinkPad-Modellnamen fehlen bei manchen BIOS-/OEM-Daten. Der reine
                // Lese-Probe des ThinkPad-Treibers ist daher zuverlässiger als das Modellfeld.
                try
                {
                    ThinkPadChargeController thinkPad = new ThinkPadChargeController(deviceName);
                    thinkPad.ReadState();
                    return thinkPad;
                }
                catch { }

                try
                {
                    LenovoConservationController lenovo = new LenovoConservationController(deviceName);
                    lenovo.ReadState();
                    return lenovo;
                }
                catch { }
            }

            if (manufacturer.IndexOf("Acer", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                try
                {
                    AcerChargeController acer = new AcerChargeController(deviceName);
                    acer.ReadState();
                    return acer;
                }
                catch { }
            }

            if (manufacturer.IndexOf("Wortmann", StringComparison.OrdinalIgnoreCase) >= 0 &&
                (model.IndexOf("1516", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 model.IndexOf("1517", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 model.IndexOf("1220663", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                try
                {
                    ClevoDchuChargeController clevo = new ClevoDchuChargeController(deviceName);
                    clevo.ReadState();
                    return clevo;
                }
                catch (Exception ex)
                {
                    return new UnsupportedChargeController(
                        deviceName,
                        "Für dieses TERRA-Modell wurde keine bestätigte FlexiCharger-Antwort gelesen; es wurde nichts geändert. " + ex.Message);
                }
            }

            return new UnsupportedChargeController(
                deviceName.Length == 0 ? "Unbekannter Laptop" : deviceName,
                "Für dieses Gerät wurde keine unterstützte Hersteller-Schnittstelle gefunden. " +
                "Unterstützt werden derzeit kompatible Dell-, Lenovo-, Acer- und testweise bestimmte TERRA/Clevo-Geräte.");
        }

        private static void ReadComputerIdentity(out string manufacturer, out string model)
        {
            manufacturer = string.Empty;
            model = string.Empty;
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "root\\cimv2", "SELECT Manufacturer, Model FROM Win32_ComputerSystem"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject item in results)
                    using (item)
                    {
                        manufacturer = Convert.ToString(item["Manufacturer"]);
                        model = Convert.ToString(item["Model"]);
                        break;
                    }
                }
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "root\\cimv2", "SELECT Name, Version FROM Win32_ComputerSystemProduct"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject item in results)
                    using (item)
                    {
                        string product = Convert.ToString(item["Name"]);
                        string version = Convert.ToString(item["Version"]);
                        if (!string.IsNullOrEmpty(product) && model.IndexOf(product, StringComparison.OrdinalIgnoreCase) < 0)
                            model = (model + " " + product).Trim();
                        if (!string.IsNullOrEmpty(version) && model.IndexOf(version, StringComparison.OrdinalIgnoreCase) < 0)
                            model = (model + " " + version).Trim();
                        break;
                    }
                }
            }
            catch { }
            manufacturer = (manufacturer ?? string.Empty).Trim();
            model = (model ?? string.Empty).Trim();
        }
    }

    internal sealed class UnsupportedChargeController : IChargeController, IChargeControllerInfo
    {
        private readonly string _device;
        private readonly string _reason;
        public UnsupportedChargeController(string device, string reason) { _device = device; _reason = reason; }
        public string DeviceName { get { return _device; } }
        public string DisplayName { get { return _device; } }
        public ChargeUiKind UiKind { get { return ChargeUiKind.FixedToggle; } }
        public string PersistenceNote { get { return "Es wurde nichts geändert."; } }
        public string LimitLabel { get { return "Nicht unterstützt"; } }
        public BiosState ReadState() { throw new BiosException(_reason); }
        public BiosState ApplyCustom(int start, int stop) { throw new BiosException(_reason); }
        public BiosState ApplyStandard() { throw new BiosException(_reason); }
    }

    internal sealed class ThinkPadChargeController : IChargeController, IChargeControllerInfo
    {
        private const string DevicePath = @"\\.\IBMPmDrv";
        private const uint IoctlMode = 0x22261C;
        private const uint IoctlReadStart = 0x22262C;
        private const uint IoctlWriteStart = 0x222630;
        private const uint IoctlReadStop = 0x222634;
        private const uint IoctlWriteStop = 0x222638;
        private readonly string _device;

        public ThinkPadChargeController(string device) { _device = device; }
        public string DeviceName { get { return _device; } }
        public string DisplayName { get { return _device + " · ThinkPad"; } }
        public ChargeUiKind UiKind { get { return ChargeUiKind.Thresholds; } }
        public string PersistenceNote { get { return "ThinkPad T480: Start 20 % / Stopp 80 % aktiv zurückgelesen und nach App-Neustarts bestätigt; tatsächlicher Ladestopp noch nicht beobachtet."; } }
        public string LimitLabel { get { return "Ladegrenze"; } }

        public BiosState ReadState()
        {
            using (SafeFileHandle handle = Open(DevicePath, 0x80000000u, 1u))
            {
                uint start = Ioctl(handle, IoctlReadStart, 1u);
                uint stop = Ioctl(handle, IoctlReadStop, 1u);
                int startValue = (int)(start & 0xFFu);
                int stopValue = (int)(stop & 0xFFu);
                if (startValue > 99 || stopValue > 100 || (stopValue != 0 && startValue >= stopValue))
                    throw new BiosException("Der ThinkPad-Treiber lieferte ungültige Laderschwellen.");

                BiosState state = new BiosState();
                state.Start = startValue;
                state.Stop = stopValue == 0 ? 100 : stopValue;
                state.StartMin = 0;
                state.StartMax = 98;
                state.StopMin = 1;
                state.StopMax = 99;
                state.CustomSupported = true;
                state.UiKind = ChargeUiKind.Thresholds;
                state.Mode = (startValue == 0 && stopValue == 0) ? "Standard" : "Custom";
                state.LimitActive = state.IsCustom;
                state.LimitLabel = LimitLabel;
                state.PersistenceNote = PersistenceNote;
                return state;
            }
        }

        public BiosState ApplyCustom(int start, int stop)
        {
            if (start < 0 || start > 98 || stop < 1 || stop > 99 || start >= stop)
                throw new BiosException("ThinkPad: Der Startwert muss zwischen 0 und 98 % liegen und unter dem Stoppwert (1–99 %) bleiben.");

            using (SafeFileHandle handle = Open(DevicePath, 0x80000000u, 1u))
            {
                uint currentStart = Ioctl(handle, IoctlReadStart, 1u) & 0xFFu;
                uint packedBattery = 1u << 8;
                Ioctl(handle, IoctlMode, packedBattery | 1u);
                if (stop <= currentStart && currentStart != 0)
                {
                    Ioctl(handle, IoctlWriteStart, packedBattery | (uint)start);
                    Ioctl(handle, IoctlWriteStop, packedBattery | (uint)stop);
                }
                else
                {
                    Ioctl(handle, IoctlWriteStop, packedBattery | (uint)stop);
                    Ioctl(handle, IoctlWriteStart, packedBattery | (uint)start);
                }
                BiosState result = ReadState();
                if (!result.IsCustom || result.Start != start || result.Stop != stop)
                    throw new BiosException("Der ThinkPad-Controller hat die neuen Schwellen nicht bestätigt.");
                return result;
            }
        }

        public BiosState ApplyStandard()
        {
            using (SafeFileHandle handle = Open(DevicePath, 0x80000000u, 1u))
            {
                uint battery = 1u << 8;
                Ioctl(handle, IoctlWriteStop, battery);
                Ioctl(handle, IoctlWriteStart, battery);
                Ioctl(handle, IoctlMode, 0u);
            }
            BiosState result = ReadState();
            if (result.IsCustom) throw new BiosException("Der ThinkPad-Controller hat den automatischen Lademodus nicht bestätigt.");
            return result;
        }

        private static SafeFileHandle Open(string path, uint access, uint share)
        {
            SafeFileHandle handle = NativeCharge.CreateFile(path, access, share, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
            if (handle == null || handle.IsInvalid)
                throw new BiosException("Der Lenovo-Treiber IBMPmDrv ist nicht erreichbar. Bitte Lenovo-Energieverwaltung/Treiber prüfen. Win32-Fehler " + Marshal.GetLastWin32Error() + ".");
            return handle;
        }

        private static uint Ioctl(SafeFileHandle handle, uint code, uint input)
        {
            uint output;
            uint returned;
            if (!NativeCharge.DeviceIoControl(handle, code, ref input, 4u, out output, 4u, out returned, IntPtr.Zero))
                throw new BiosException("Der Lenovo-Treiber hat den Zugriff abgelehnt. Win32-Fehler " + Marshal.GetLastWin32Error() + ".");
            if (returned != 4u || (output & 0x80000000u) != 0)
                throw new BiosException("Der Lenovo-Treiber hat die Ladegrenzen abgelehnt (Antwort 0x" + output.ToString("X8") + ").");
            return output;
        }
    }

    internal sealed class LenovoConservationController : IChargeController, IChargeControllerInfo
    {
        private const string DevicePath = @"\\.\EnergyDrv";
        private const uint IoctlChargeMode = 0x831020F8;
        private readonly string _device;

        public LenovoConservationController(string device) { _device = device; }
        public string DeviceName { get { return _device; } }
        public string DisplayName { get { return _device + " · Lenovo"; } }
        public ChargeUiKind UiKind { get { return ChargeUiKind.FixedToggle; } }
        public string PersistenceNote { get { return "Noch nicht auf echter Lenovo-Hardware dieses Projekts getestet. Grenze modellabhängig (typisch etwa 80 %)."; } }
        public string LimitLabel { get { return "Lenovo-Erhaltungsmodus"; } }

        public BiosState ReadState()
        {
            using (SafeFileHandle handle = Open())
            {
                uint raw = Ioctl(handle, 0xFFu);
                bool enabled = (raw & 0x20u) != 0;
                BiosState state = new BiosState();
                state.UiKind = ChargeUiKind.FixedToggle;
                state.Mode = enabled ? "Enabled" : "Standard";
                state.LimitActive = enabled;
                state.FixedLimit = 80;
                state.LimitLabel = LimitLabel;
                state.PersistenceNote = PersistenceNote;
                return state;
            }
        }

        public BiosState ApplyCustom(int start, int stop)
        {
            SetMode(true);
            BiosState result = ReadState();
            if (!result.LimitActive) throw new BiosException("Lenovo hat den Erhaltungsmodus nicht bestätigt.");
            return result;
        }

        public BiosState ApplyStandard()
        {
            SetMode(false);
            BiosState result = ReadState();
            if (result.LimitActive) throw new BiosException("Lenovo hat das normale Laden nicht bestätigt.");
            return result;
        }

        private void SetMode(bool enabled)
        {
            using (SafeFileHandle handle = Open())
            {
                if (enabled)
                {
                    Ioctl(handle, 0x08u);
                    Ioctl(handle, 0x03u);
                }
                else
                {
                    Ioctl(handle, 0x05u);
                    Ioctl(handle, 0x08u);
                }
            }
        }

        private static SafeFileHandle Open()
        {
            SafeFileHandle handle = NativeCharge.CreateFile(DevicePath, 0xC0000000u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
            if (handle == null || handle.IsInvalid)
                throw new BiosException("Der Lenovo-Energietreiber EnergyDrv ist nicht erreichbar. Lenovo Vantage bzw. die Lenovo-Energiedienstprogramme prüfen. Win32-Fehler " + Marshal.GetLastWin32Error() + ".");
            return handle;
        }

        private static uint Ioctl(SafeFileHandle handle, uint input)
        {
            uint output;
            uint returned;
            if (!NativeCharge.DeviceIoControl(handle, IoctlChargeMode, ref input, 4u, out output, 4u, out returned, IntPtr.Zero))
                throw new BiosException("Lenovo EnergyDrv hat den Zugriff abgelehnt. Win32-Fehler " + Marshal.GetLastWin32Error() + ".");
            if (returned != 4u || (output & 0x80000000u) != 0)
                throw new BiosException("Lenovo EnergyDrv hat den Moduswechsel abgelehnt.");
            return output;
        }
    }

    internal sealed class AcerChargeController : IChargeController, IChargeControllerInfo
    {
        private const string Namespace = "root\\wmi";
        private readonly string _device;
        private readonly object _gate = new object();

        public AcerChargeController(string device) { _device = device; }
        public string DeviceName { get { return _device; } }
        public string DisplayName { get { return _device + " · Acer"; } }
        public ChargeUiKind UiKind { get { return ChargeUiKind.FixedToggle; } }
        public string PersistenceNote { get { return "Noch nicht auf echter Acer-Hardware dieses Projekts getestet. Grenze modellabhängig, oft etwa 80 %."; } }
        public string LimitLabel { get { return "Battery Health Mode"; } }

        public BiosState ReadState()
        {
            lock (_gate)
            {
                ManagementObject instance = GetInstance();
                try
                {
                    using (ManagementBaseObject input = instance.GetMethodParameters("GetBatteryHealthControlStatus"))
                    {
                        input["uBatteryNo"] = (byte)1;
                        input["uFunctionQuery"] = (byte)1;
                        input["uReserved"] = new byte[2];
                        using (ManagementBaseObject output = instance.InvokeMethod("GetBatteryHealthControlStatus", input, null))
                        {
                            int firmware = DecodeReturn(output["uReturn"]);
                            byte[] features = AsBytes(output["uFunctionList"]);
                            byte[] status = AsBytes(output["uFunctionStatus"]);
                            if (firmware != 0 || features == null || features.Length < 1 || status == null || status.Length < 5)
                                throw new BiosException("Die Acer-Firmware lieferte keinen gültigen Battery Health Mode-Status.");
                            if ((features[0] & 1) == 0)
                                throw new BiosException("Dieses Acer-Modell unterstützt Battery Health Mode nicht.");
                            BiosState state = new BiosState();
                            state.UiKind = ChargeUiKind.FixedToggle;
                            state.LimitActive = status[0] != 0;
                            state.Mode = state.LimitActive ? "Enabled" : "Standard";
                            state.FixedLimit = 80;
                            state.LimitLabel = LimitLabel;
                            state.PersistenceNote = PersistenceNote;
                            return state;
                        }
                    }
                }
                finally { instance.Dispose(); }
            }
        }

        public BiosState ApplyCustom(int start, int stop) { return SetEnabled(true); }
        public BiosState ApplyStandard() { return SetEnabled(false); }

        private BiosState SetEnabled(bool enabled)
        {
            lock (_gate)
            {
                ManagementObject instance = GetInstance();
                try
                {
                    // Erst lesen: nur schreiben, wenn die Firmware das Merkmal meldet.
                    BiosState before = ReadState();
                    if (before.LimitActive == enabled) return before;
                    using (ManagementBaseObject input = instance.GetMethodParameters("SetBatteryHealthControl"))
                    {
                        input["uBatteryNo"] = (byte)1;
                        input["uFunctionMask"] = (byte)1;
                        input["uFunctionStatus"] = (byte)(enabled ? 1 : 0);
                        input["uReservedIn"] = new byte[5];
                        using (ManagementBaseObject output = instance.InvokeMethod("SetBatteryHealthControl", input, null))
                        {
                            int code = DecodeReturn(output["uReturn"]);
                            if (code != 0) throw new BiosException("Acer Battery Health Mode wurde von der Firmware abgelehnt (Code " + code + ").");
                        }
                    }
                }
                finally { instance.Dispose(); }

                BiosState result = null;
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    if (attempt > 0) System.Threading.Thread.Sleep(150);
                    result = ReadState();
                    if (result.LimitActive == enabled) return result;
                }
                throw new BiosException("Acer hat die Änderung nicht bestätigt. Bitte prüfen Sie Acer Care Center bzw. das Acer-BIOS.");
            }
        }

        private static ManagementObject GetInstance()
        {
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(Namespace, "SELECT * FROM BatteryControl"))
            using (ManagementObjectCollection results = searcher.Get())
            {
                foreach (ManagementObject item in results) return item;
            }
            throw new BiosException("Die Acer BatteryControl-Schnittstelle ist auf diesem Gerät nicht verfügbar.");
        }

        private static int DecodeReturn(object value)
        {
            byte[] bytes = AsBytes(value);
            if (bytes != null && bytes.Length >= 2) return bytes[0] | (bytes[1] << 8);
            if (value == null) return -1;
            try { return Convert.ToInt32(value); } catch { return -1; }
        }

        private static byte[] AsBytes(object value)
        {
            byte[] bytes = value as byte[];
            if (bytes != null) return bytes;
            object[] items = value as object[];
            if (items == null) return null;
            byte[] result = new byte[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                try { result[i] = Convert.ToByte(items[i]); }
                catch { return null; }
            }
            return result;
        }
    }

    internal static class NativeCharge
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
            uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool DeviceIoControl(SafeFileHandle device, uint code, ref uint input, uint inputSize,
            out uint output, uint outputSize, out uint returned, IntPtr overlapped);
    }
}
