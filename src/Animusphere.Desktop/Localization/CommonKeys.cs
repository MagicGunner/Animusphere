namespace Animusphere.Desktop.Localization;

/// <summary>
/// Typed keys of the shared vocabulary (menus, commands, units, status, languages, error messages).
/// Every constant must exist in <see cref="CommonCatalog"/> in both languages; the test suite enforces it.
/// </summary>
public static class CommonKeys
{
    public static class Menu
    {
        public const string File = "common.menu.file";
        public const string Edit = "common.menu.edit";
        public const string View = "common.menu.view";
        public const string Tools = "common.menu.tools";
        public const string Language = "common.menu.language";
        public const string Theme = "common.menu.theme";
        public const string Help = "common.menu.help";
        public const string FileNew = "common.menu.file_new";
        public const string FileOpen = "common.menu.file_open";
        public const string FileSave = "common.menu.file_save";
        public const string FileSaveAs = "common.menu.file_save_as";
        public const string FileClose = "common.menu.file_close";
        public const string FileExit = "common.menu.file_exit";
        public const string EditUndo = "common.menu.edit_undo";
        public const string EditRedo = "common.menu.edit_redo";
        public const string ViewResetLayout = "common.menu.view_reset_layout";
        public const string ThemeLight = "common.menu.theme_light";
        public const string ThemeDark = "common.menu.theme_dark";
        public const string ThemeSystem = "common.menu.theme_system";
        public const string HelpAbout = "common.menu.help_about";
    }

    public static class Command
    {
        public const string Ok = "common.command.ok";
        public const string Cancel = "common.command.cancel";
        public const string Apply = "common.command.apply";
        public const string Reset = "common.command.reset";
        public const string Close = "common.command.close";
        public const string Retry = "common.command.retry";
        public const string Details = "common.command.details";
        public const string Import = "common.command.import";
        public const string Export = "common.command.export";
        public const string Browse = "common.command.browse";
        public const string Copy = "common.command.copy";
        public const string Delete = "common.command.delete";
        public const string Yes = "common.command.yes";
        public const string No = "common.command.no";
        public const string Save = "common.command.save";
        public const string Discard = "common.command.discard";
    }

    /// <summary>Each unit has a <c>.symbol</c> (display notation) and a <c>.name</c> key.</summary>
    public static class Unit
    {
        public const string MillimeterSymbol = "common.unit.mm.symbol";
        public const string MillimeterName = "common.unit.mm.name";
        public const string MeterSymbol = "common.unit.m.symbol";
        public const string MeterName = "common.unit.m.name";
        public const string MegapascalSymbol = "common.unit.mpa.symbol";
        public const string MegapascalName = "common.unit.mpa.name";
        public const string GigapascalSymbol = "common.unit.gpa.symbol";
        public const string GigapascalName = "common.unit.gpa.name";
        public const string NewtonSymbol = "common.unit.n.symbol";
        public const string NewtonName = "common.unit.n.name";
        public const string KilonewtonSymbol = "common.unit.kn.symbol";
        public const string KilonewtonName = "common.unit.kn.name";
        public const string NewtonMillimeterSymbol = "common.unit.nmm.symbol";
        public const string NewtonMillimeterName = "common.unit.nmm.name";
        public const string KilonewtonMeterSymbol = "common.unit.knm.symbol";
        public const string KilonewtonMeterName = "common.unit.knm.name";
        public const string RadianSymbol = "common.unit.rad.symbol";
        public const string RadianName = "common.unit.rad.name";
        public const string DegreeSymbol = "common.unit.deg.symbol";
        public const string DegreeName = "common.unit.deg.name";
        public const string DimensionlessSymbol = "common.unit.none.symbol";
        public const string DimensionlessName = "common.unit.none.name";
    }

    public static class Status
    {
        public const string Ready = "common.status.ready";
        public const string Loading = "common.status.loading";
        public const string Running = "common.status.running";
        public const string Completed = "common.status.completed";
        public const string Failed = "common.status.failed";
        public const string Cancelled = "common.status.cancelled";
        public const string Locked = "common.status.locked";
        public const string Unavailable = "common.status.unavailable";
        public const string NotRun = "common.status.not_run";
        public const string Blocked = "common.status.blocked";
        public const string Stale = "common.status.stale";
        public const string Valid = "common.status.valid";
        public const string Invalid = "common.status.invalid";
        public const string Dirty = "common.status.dirty";
        public const string Saved = "common.status.saved";
        public const string Unclassified = "common.status.unclassified";
        public const string Unverified = "common.status.unverified";
    }

    /// <summary>Native names; identical in every language so a user can always find their own.</summary>
    public static class Language
    {
        public const string ZhCn = "common.language.zh_cn";
        public const string En = "common.language.en";
    }

    /// <summary>Messages for stable machine codes; <see cref="LocalizationKeys.ForErrorCode"/> maps code to key.</summary>
    public static class Error
    {
        public const string UnknownCode = "COMMON_UNKNOWN";
        public const string InvalidArgumentCode = "COMMON_INVALID_ARGUMENT";
        public const string InvalidStateCode = "COMMON_INVALID_STATE";
        public const string IoFailureCode = "COMMON_IO_FAILURE";
        public const string FileNotFoundCode = "COMMON_FILE_NOT_FOUND";
        public const string CorruptDataCode = "COMMON_CORRUPT_DATA";
        public const string UnsupportedVersionCode = "COMMON_UNSUPPORTED_VERSION";
        public const string CancelledCode = "COMMON_CANCELLED";
        public const string NotAvailableCode = "COMMON_NOT_AVAILABLE";
        public const string SolverLockedCode = "COMMON_SOLVER_LOCKED";
        public const string StaleResultCode = "COMMON_STALE_RESULT";
        public const string LanguageUnsupportedCode = "COMMON_LANGUAGE_UNSUPPORTED";
        public const string MissingResourceCode = "COMMON_MISSING_RESOURCE";

        public static IReadOnlyList<string> AllCodes { get; } =
        [
            UnknownCode, InvalidArgumentCode, InvalidStateCode, IoFailureCode, FileNotFoundCode,
            CorruptDataCode, UnsupportedVersionCode, CancelledCode, NotAvailableCode, SolverLockedCode,
            StaleResultCode, LanguageUnsupportedCode, MissingResourceCode
        ];

        public static string KeyFor(string code) => LocalizationKeys.ForErrorCode(LocalizationModules.Common, code);
    }
}
