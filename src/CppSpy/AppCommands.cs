using System.Windows.Input;

namespace CppSpy.App;

public static class AppCommands
{
	public static readonly RoutedUICommand OpenProject = Make("Open Project...", "OpenProject", Key.O, ModifierKeys.Control | ModifierKeys.Shift);

	public static readonly RoutedUICommand ExportPatched = Make("Export Patched .so...", "ExportPatched", Key.E, ModifierKeys.Control);

	public static readonly RoutedUICommand CloseTab = Make("Close Tab", "CloseTab", Key.W, ModifierKeys.Control);

	public static readonly RoutedUICommand Jump = Make("Jump to Address...", "Jump", Key.G, ModifierKeys.Control);

	public static readonly RoutedUICommand GoToAnything = Make("Go to Anything...", "GoToAnything", Key.P, ModifierKeys.Control);

	public static readonly RoutedUICommand CommandPalette = Make("Command Palette...", "CommandPalette", Key.P, ModifierKeys.Control | ModifierKeys.Shift);

	public static readonly RoutedUICommand Search = Make("Search Everything...", "Search", Key.F, ModifierKeys.Control | ModifierKeys.Shift);

	public static readonly RoutedUICommand Back = Make("Back", "Back", Key.Left, ModifierKeys.Alt, Key.BrowserBack);

	public static readonly RoutedUICommand Forward = Make("Forward", "Forward", Key.Right, ModifierKeys.Alt, Key.BrowserForward);

	public static readonly RoutedUICommand FocusNavigator = Make("Filter Sidebar", "FocusNavigator", Key.L, ModifierKeys.Control);

	public static readonly RoutedUICommand Cfg = Make("Control Flow Graph", "Cfg", Key.G, ModifierKeys.Control | ModifierKeys.Shift);

	public static readonly RoutedUICommand ExportDot = Make("Export CFG as DOT...", "ExportDot");

	public static readonly RoutedUICommand Symbols = Make("Imports && Exports", "Symbols", Key.I, ModifierKeys.Control | ModifierKeys.Shift);

	public static readonly RoutedUICommand Rename = Make("Rename Function...", "Rename");

	public static readonly RoutedUICommand LoadMetadata = Make("Load global-metadata.dat...", "LoadMetadata", Key.M, ModifierKeys.Control | ModifierKeys.Shift);

	public static readonly RoutedUICommand SaveRepairedMetadata = Make("Save Repaired global-metadata.dat...", "SaveRepairedMetadata");

	public static readonly RoutedUICommand DeobfuscateMetadata = Make("Deobfuscate BeeByte / Mfuscator Metadata...", "DeobfuscateMetadata");

	public static readonly RoutedUICommand ShowScripts = Make("Show Scripts", "ShowScripts", Key.D5, ModifierKeys.Alt);

	public static readonly RoutedUICommand ExportAllScripts = Make("Export All Scripts (C# + C++)...", "ExportAllScripts");

	public static readonly RoutedUICommand ScanAntiCheat = Make("Scan for Anti-Cheat Checks...", "ScanAntiCheat");

	public static readonly RoutedUICommand ExportDump = Make("Export C# Dump (dump.cs)...", "ExportDump");

	public static readonly RoutedUICommand ExportScript = Make("Export script.json (Il2CppDumper)...", "ExportScript");

	public static readonly RoutedUICommand ExportIda = Make("Export Names for IDA (Python)...", "ExportIda");

	public static readonly RoutedUICommand ExportGhidra = Make("Export Names for Ghidra (Python)...", "ExportGhidra");

	public static readonly RoutedUICommand ActivateLicense = Make("Activate License...", "ActivateLicense");

	public static readonly RoutedUICommand DeactivateLicense = Make("Deactivate License", "DeactivateLicense");

	public static readonly RoutedUICommand Console = Make("Console", "Console", Key.Oem3, ModifierKeys.Control);

	public static readonly RoutedUICommand RunScript = Make("Run Script...", "RunScript");

	public static readonly RoutedUICommand RevertPatches = Make("Revert All Patches", "RevertPatches");

	public static readonly RoutedUICommand ShowFunctions = Make("Show Functions", "ShowFunctions", Key.D1, ModifierKeys.Alt);

	public static readonly RoutedUICommand ShowTypes = Make("Show Types", "ShowTypes", Key.D2, ModifierKeys.Alt);

	public static readonly RoutedUICommand ShowStrings = Make("Show Strings", "ShowStrings", Key.D3, ModifierKeys.Alt);

	public static readonly RoutedUICommand ShowBinary = Make("Show Binary", "ShowBinary", Key.D4, ModifierKeys.Alt);

	private static RoutedUICommand Make(string text, string name, Key key = Key.None, ModifierKeys mods = ModifierKeys.None, Key alt = Key.None, ModifierKeys altMods = ModifierKeys.None)
	{
		InputGestureCollection inputGestureCollection = new InputGestureCollection();
		if (key != Key.None)
		{
			inputGestureCollection.Add(new KeyGesture(key, mods));
		}
		if (alt != Key.None)
		{
			inputGestureCollection.Add(new KeyGesture(alt, altMods));
		}
		return new RoutedUICommand(text, name, typeof(AppCommands), inputGestureCollection);
	}
}
