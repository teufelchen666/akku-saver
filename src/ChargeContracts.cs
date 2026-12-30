using System;

namespace AkkuSaver
{
    public enum ChargeUiKind
    {
        Thresholds,
        FixedToggle
    }

    /// <summary>Aktueller Ladezustand aus dem BIOS/EC oder Herstellertreiber.</summary>
    public sealed class BiosState
    {
        public string Mode;
        public int Start;
        public int Stop;
        public int StartMin;
        public int StartMax;
        public int StopMin;
        public int StopMax;
        public bool CustomSupported;
        public string[] PossibleModes;
        public ChargeUiKind UiKind;
        public bool LimitActive;
        public bool ReadOnly;
        public int FixedLimit;
        public string LimitLabel;
        public string PersistenceNote;

        public bool IsCustom
        {
            get { return string.Equals(Mode, "Custom", StringComparison.OrdinalIgnoreCase); }
        }

        public int EffectiveStopLimit
        {
            get
            {
                if (UiKind == ChargeUiKind.FixedToggle && LimitActive) return FixedLimit;
                if (IsCustom) return Stop;
                if (string.Equals(Mode, "PrimAcUse", StringComparison.OrdinalIgnoreCase)) return 80;
                return 0;
            }
        }
    }

    public interface IChargeController
    {
        string DeviceName { get; }
        BiosState ReadState();
        BiosState ApplyCustom(int start, int stop);
        BiosState ApplyStandard();
    }

    /// <summary>Zusätzliche Angaben für die herstellerneutrale Oberfläche.</summary>
    public interface IChargeControllerInfo
    {
        string DisplayName { get; }
        ChargeUiKind UiKind { get; }
        string PersistenceNote { get; }
        string LimitLabel { get; }
    }

    public sealed class BiosException : Exception
    {
        public int Status { get; private set; }

        public BiosException(string message) : base(message) { Status = -1; }
        public BiosException(string message, Exception inner) : base(message, inner) { Status = -1; }
        public BiosException(string message, int status) : base(message) { Status = status; }
    }
}
