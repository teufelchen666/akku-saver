using System;
using System.Management;

namespace AkkuSaver
{
    /// <summary>
    /// Steuert die Ladegrenzen von Dell-Laptops direkt über das BIOS-WMI-Interface
    /// (root\dcim\sysman\biosattributes, Klasse BIOSAttributeInterface).
    /// Benötigt Administratorrechte. Getestet auf einem Dell XPS 15 9570.
    /// </summary>
    public sealed class DellChargeController : IChargeController
    {
        private const string Namespace = "root\\dcim\\sysman\\biosattributes";
        private const string AttrMode = "PrimaryBattChargeCfg";
        private const string AttrStart = "CustomChargeStart";
        private const string AttrStop = "CustomChargeStop";
        private const int MinGap = 5;

        private readonly string _deviceName;

        public DellChargeController()
        {
            _deviceName = ReadDeviceName();
        }

        public string DeviceName
        {
            get { return _deviceName; }
        }

        // ------------------------------------------------------------------
        // Lesen
        // ------------------------------------------------------------------

        public BiosState ReadState()
        {
            try
            {
                BiosState state = new BiosState();
                state.StartMin = 50;
                state.StartMax = 95;
                state.StopMin = 55;
                state.StopMax = 100;
                state.Start = 75;
                state.Stop = 80;
                state.PossibleModes = new string[0];

                bool modeFound = false;
                bool startFound = false;
                bool stopFound = false;

                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    Namespace, "SELECT AttributeName, CurrentValue, PossibleValue FROM EnumerationAttribute"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        using (obj)
                        {
                            string name = AsString(obj["AttributeName"]);
                            if (string.Equals(name, AttrMode, StringComparison.OrdinalIgnoreCase))
                            {
                                state.Mode = AsString(obj["CurrentValue"]);
                                string[] possible = obj["PossibleValue"] as string[];
                                if (possible != null) state.PossibleModes = possible;
                                foreach (string p in state.PossibleModes)
                                {
                                    if (string.Equals(p, "Custom", StringComparison.OrdinalIgnoreCase))
                                        state.CustomSupported = true;
                                }
                                modeFound = true;
                            }
                        }
                    }
                }

                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    Namespace, "SELECT AttributeName, CurrentValue, LowerBound, UpperBound FROM IntegerAttribute"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        using (obj)
                        {
                            string name = AsString(obj["AttributeName"]);
                            if (string.Equals(name, AttrStart, StringComparison.OrdinalIgnoreCase))
                            {
                                state.Start = AsInt(obj["CurrentValue"], state.Start);
                                int lb = AsInt(obj["LowerBound"], state.StartMin);
                                int ub = AsInt(obj["UpperBound"], state.StartMax);
                                if (lb >= 0 && lb < ub && ub <= 100)
                                {
                                    state.StartMin = lb;
                                    state.StartMax = ub;
                                }
                                startFound = true;
                            }
                            else if (string.Equals(name, AttrStop, StringComparison.OrdinalIgnoreCase))
                            {
                                state.Stop = AsInt(obj["CurrentValue"], state.Stop);
                                int lb = AsInt(obj["LowerBound"], state.StopMin);
                                int ub = AsInt(obj["UpperBound"], state.StopMax);
                                if (lb >= 0 && lb < ub && ub <= 100)
                                {
                                    state.StopMin = lb;
                                    state.StopMax = ub;
                                }
                                stopFound = true;
                            }
                        }
                    }
                }

                if (!modeFound)
                {
                    throw new BiosException(
                        "Dieses BIOS stellt keine Ladekonfiguration (PrimaryBattChargeCfg) bereit. " +
                        "Das Tool funktioniert nur auf kompatiblen Dell-Laptops.");
                }
                if (!startFound || !stopFound)
                {
                    state.CustomSupported = false;
                }
                return state;
            }
            catch (BiosException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw Wrap(ex);
            }
        }

        // ------------------------------------------------------------------
        // Schreiben
        // ------------------------------------------------------------------

        public BiosState ApplyCustom(int start, int stop)
        {
            BiosState original = ReadState();
            if (!original.CustomSupported)
            {
                throw new BiosException(
                    "Dieses BIOS unterstützt keine benutzerdefinierte Ladegrenze (Custom). " +
                    "Verfügbar sind: " + string.Join(", ", original.PossibleModes) + ".");
            }
            ValidateTarget(original, start, stop);

            try
            {
                BiosState current = original;
                if (!current.IsCustom)
                {
                    SetAttribute(AttrMode, "Custom", "Ladegrenze aktivieren");
                    current = ReadState();
                    if (!current.IsCustom)
                    {
                        throw new BiosException("Das BIOS hat den benutzerdefinierten Modus nicht übernommen.");
                    }
                }

                // Reihenfolge so waehlen, dass Start < Stopp jederzeit gueltig bleibt.
                if (start >= current.Stop)
                {
                    if (stop != current.Stop) SetAttribute(AttrStop, stop.ToString(), "Stopp-Wert");
                    if (start != current.Start) SetAttribute(AttrStart, start.ToString(), "Start-Wert");
                }
                else
                {
                    if (start != current.Start) SetAttribute(AttrStart, start.ToString(), "Start-Wert");
                    if (stop != current.Stop) SetAttribute(AttrStop, stop.ToString(), "Stopp-Wert");
                }

                BiosState final = ReadState();
                if (!final.IsCustom || final.Start != start || final.Stop != stop)
                {
                    throw new BiosException(
                        "Das BIOS hat die neuen Werte nicht vollständig übernommen (gelesen: " +
                        DescribeState(final) + ").");
                }
                return final;
            }
            catch (BiosException)
            {
                TryRollback(original);
                throw;
            }
            catch (Exception ex)
            {
                TryRollback(original);
                throw Wrap(ex);
            }
        }

        public BiosState ApplyStandard()
        {
            BiosState original = ReadState();
            try
            {
                if (!string.Equals(original.Mode, "Standard", StringComparison.OrdinalIgnoreCase))
                {
                    SetAttribute(AttrMode, "Standard", "Lademodus");
                }
                BiosState final = ReadState();
                if (!string.Equals(final.Mode, "Standard", StringComparison.OrdinalIgnoreCase))
                {
                    throw new BiosException(
                        "Das BIOS hat den Standardmodus nicht übernommen (gelesen: " + DescribeState(final) + ").");
                }
                return final;
            }
            catch (BiosException)
            {
                TryRollback(original);
                throw;
            }
            catch (Exception ex)
            {
                TryRollback(original);
                throw Wrap(ex);
            }
        }

        // ------------------------------------------------------------------
        // Interne Helfer
        // ------------------------------------------------------------------

        private static void SetAttribute(string name, string value, string label)
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    Namespace, "SELECT * FROM BIOSAttributeInterface"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject instance in results)
                    {
                        using (instance)
                        using (ManagementBaseObject inParams = instance.GetMethodParameters("SetAttribute"))
                        {
                            inParams["AttributeName"] = name;
                            inParams["AttributeValue"] = value;
                            inParams["SecHandle"] = new byte[0];
                            inParams["SecHndCount"] = (uint)0;
                            inParams["SecType"] = (uint)0;

                            using (ManagementBaseObject outParams = instance.InvokeMethod("SetAttribute", inParams, null))
                            {
                                if (outParams == null)
                                {
                                    throw new BiosException(
                                        "Das BIOS hat auf die Einstellung \"" + label + "\" (" + value + ") keine Antwort geliefert.");
                                }

                                // Die Dell-Schnittstelle liefert den Ausgabeparameter "Status"
                                // (0 = Erfolg). Manche Varianten liefern zusaetzlich "ReturnValue".
                                // Wichtig: nicht per Name indexieren, sondern aufzaehlen –
                                // PropertyDataCollection wirft bei fehlenden Namen eine Exception.
                                bool hasStatus = false;
                                bool hasReturn = false;
                                bool ok = true;
                                int status = 0;

                                foreach (PropertyData pd in outParams.Properties)
                                {
                                    if (string.Equals(pd.Name, "Status", StringComparison.OrdinalIgnoreCase))
                                    {
                                        hasStatus = true;
                                        try { status = Convert.ToInt32(pd.Value); }
                                        catch { status = -1; }
                                    }
                                    else if (string.Equals(pd.Name, "ReturnValue", StringComparison.OrdinalIgnoreCase))
                                    {
                                        hasReturn = true;
                                        try { ok = Convert.ToBoolean(pd.Value); }
                                        catch { ok = true; }
                                    }
                                }

                                if (!hasStatus && !hasReturn)
                                {
                                    throw new BiosException(
                                        "Das BIOS hat auf die Einstellung \"" + label + "\" (" + value + ") keine verwertbare Antwort geliefert.");
                                }
                                if (!hasStatus)
                                {
                                    status = ok ? 0 : 1;
                                }
                                if (!ok || status != 0)
                                {
                                    throw new BiosException(
                                        "Das BIOS hat die Einstellung \"" + label + "\" (" + value + ") abgelehnt: " +
                                        StatusText(status) + ".");
                                }
                                return;
                            }
                        }
                    }
                }
                throw new BiosException("Die BIOS-Schnittstelle (BIOSAttributeInterface) wurde nicht gefunden.");
            }
            catch (BiosException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw Wrap(ex);
            }
        }

        private static void TryRollback(BiosState original)
        {
            try
            {
                if (original.IsCustom)
                {
                    try { SetAttribute(AttrStop, original.Stop.ToString(), "Stopp-Wert"); } catch { }
                    try { SetAttribute(AttrStart, original.Start.ToString(), "Start-Wert"); } catch { }
                }
                else if (original.Mode != null)
                {
                    try { SetAttribute(AttrMode, original.Mode, "Lademodus"); } catch { }
                }
            }
            catch
            {
                // Rollback ist nur ein Best-Effort-Versuch.
            }
        }

        private static void ValidateTarget(BiosState s, int start, int stop)
        {
            if (start < s.StartMin || start > s.StartMax)
            {
                throw new BiosException(
                    "Der Startwert " + start + " % liegt außerhalb des gültigen Bereichs (" +
                    s.StartMin + "–" + s.StartMax + " %).");
            }
            if (stop < s.StopMin || stop > s.StopMax)
            {
                throw new BiosException(
                    "Der Stoppwert " + stop + " % liegt außerhalb des gültigen Bereichs (" +
                    s.StopMin + "–" + s.StopMax + " %).");
            }
            if (start > stop - MinGap)
            {
                throw new BiosException(
                    "Der Startwert muss mindestens " + MinGap + " Prozentpunkte unter dem Stoppwert liegen.");
            }
        }

        private static string DescribeState(BiosState s)
        {
            return "Modus " + s.Mode + ", Start " + s.Start + " %, Stopp " + s.Stop + " %";
        }

        private static string StatusText(int status)
        {
            switch (status)
            {
                case 0: return "Erfolgreich";
                case 1: return "vom BIOS abgelehnt";
                case 2: return "ungültiger Wert";
                case 3: return "Zugriff verweigert (evtl. ist ein BIOS-Administratorpasswort gesetzt)";
                case 4: return "nicht unterstützt";
                case 5: return "Speicherfehler";
                case 6: return "Protokollfehler";
                default: return "unbekannter Fehler";
            }
        }

        private static BiosException Wrap(Exception ex)
        {
            string message = (ex.Message ?? string.Empty).ToLowerInvariant();
            if (ex is UnauthorizedAccessException ||
                message.Contains("access denied") || message.Contains("access is denied") ||
                message.Contains("zugriff verweigert"))
            {
                return new BiosException(
                    "Kein Zugriff auf die BIOS-Schnittstelle. Bitte das Tool als Administrator ausführen.", ex);
            }
            if (ex is ManagementException)
            {
                ManagementException me = (ManagementException)ex;
                if (me.ErrorCode == ManagementStatus.InvalidNamespace ||
                    me.ErrorCode == ManagementStatus.InvalidClass)
                {
                    return new BiosException(
                        "Die Dell-BIOS-Schnittstelle ist auf diesem Gerät nicht verfügbar. " +
                        "Das Tool funktioniert nur auf kompatiblen Dell-Laptops.", ex);
                }
                return new BiosException("Fehler beim Zugriff auf die BIOS-Schnittstelle: " + ex.Message, ex);
            }
            return new BiosException("Fehler beim Zugriff auf die BIOS-Schnittstelle: " + ex.Message, ex);
        }

        private static string AsString(object value)
        {
            if (value == null) return string.Empty;
            return Convert.ToString(value).Trim();
        }

        private static int AsInt(object value, int fallback)
        {
            if (value == null) return fallback;
            try { return Convert.ToInt32(value); }
            catch { return fallback; }
        }

        private static string ReadDeviceName()
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "root\\cimv2", "SELECT Manufacturer, Model FROM Win32_ComputerSystem"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        using (obj)
                        {
                            string manufacturer = AsString(obj["Manufacturer"]);
                            string model = AsString(obj["Model"]);
                            if (manufacturer.StartsWith("Dell", StringComparison.OrdinalIgnoreCase))
                                manufacturer = "Dell";
                            string name = (manufacturer + " " + model).Trim();
                            if (name.Length > 0) return name;
                        }
                    }
                }
            }
            catch
            {
                // Gerätename ist nur kosmetisch.
            }
            return "Dell";
        }
    }
}
