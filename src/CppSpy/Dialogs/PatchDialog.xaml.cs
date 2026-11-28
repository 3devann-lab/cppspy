using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using CppSpy.Core;
using CppSpy.Core.Analysis;
using CppSpy.Core.Arch;

namespace CppSpy.App.Dialogs;

public partial class PatchDialog : Window
{
	private readonly BinaryImage _image;

	private readonly ulong _addr;

	private byte[]? _bytes;

	private PatchDialog(BinaryImage image, ulong addr, string initialAsm, bool hexMode)
	{
		InitializeComponent();
		_image = image;
		_addr = addr;
		TextBlock textBlock = Where;
		string obj = $"Address 0x{addr:X}";
		ulong? num = image.VaddrToOffset(addr);
		object obj2;
		if (num.HasValue)
		{
			ulong valueOrDefault = num.GetValueOrDefault();
			obj2 = $"   (file offset 0x{valueOrDefault:X})";
		}
		else
		{
			obj2 = "";
		}
		textBlock.Text = obj + (string?)obj2;
		if (hexMode)
		{
			HexMode.IsChecked = true;
		}
		Box.Text = initialAsm;
		base.Loaded += delegate
		{
			Box.Focus();
			Box.SelectAll();
		};
		Refresh();
	}

	internal static PatchDialog Create(Window owner, BinaryImage image, ulong addr, string initialAsm, bool hexMode = false)
	{
		return new PatchDialog(image, addr, initialAsm, hexMode)
		{
			Owner = owner
		};
	}

	public static byte[]? Ask(Window owner, BinaryImage image, ulong addr, string initialAsm, bool hexMode = false)
	{
		PatchDialog patchDialog = new PatchDialog(image, addr, initialAsm, hexMode)
		{
			Owner = owner
		};
		if (patchDialog.ShowDialog() != true)
		{
			return null;
		}
		return patchDialog._bytes;
	}

	private void OnModeChanged(object sender, RoutedEventArgs e)
	{
		if (base.IsLoaded)
		{
			Refresh();
		}
	}

	private void OnTextChanged(object sender, TextChangedEventArgs e)
	{
		if (base.IsLoaded)
		{
			Refresh();
		}
	}

	private void Refresh()
	{
		_bytes = null;
		Result<byte[]> result = ((AsmMode.IsChecked == true) ? Arm64Assembler.Assemble(Box.Text, _addr) : AddressResolver.ParseHexBytes(Box.Text));
		if (!result.IsOk)
		{
			Status.Text = result.Error;
			Status.Foreground = Brushes.IndianRed;
			Preview.Text = "";
			Ok.IsEnabled = false;
			return;
		}
		_bytes = result.Value;
		ReadOnlyMemory<byte>? readOnlyMemory = _image.ReadAt(_addr, _bytes.Length);
		bool flag = readOnlyMemory.HasValue && readOnlyMemory.GetValueOrDefault().Length == _bytes.Length;
		Status.Text = (flag ? $"{_bytes.Length} byte(s) will be written." : "The patch would run past the end of the file.");
		Status.Foreground = (flag ? SystemColors.ControlTextBrush : Brushes.IndianRed);
		Ok.IsEnabled = flag;
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("new:  " + Convert.ToHexString(_bytes));
		if (_bytes.Length % 4 == 0)
		{
			foreach (Instruction item in Arm64Disassembler.Disassemble(_bytes, _addr))
			{
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder3 = stringBuilder2;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(5, 3, stringBuilder2);
				handler.AppendLiteral("  ");
				handler.AppendFormatted(item.Addr, "X8");
				handler.AppendLiteral("  ");
				handler.AppendFormatted(item.Mnemonic);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(item.OpStr);
				stringBuilder3.AppendLine(ref handler);
			}
		}
		if (flag && readOnlyMemory.HasValue)
		{
			ReadOnlyMemory<byte> valueOrDefault = readOnlyMemory.GetValueOrDefault();
			stringBuilder.AppendLine("was:  " + Convert.ToHexString(valueOrDefault.Span));
			if (valueOrDefault.Length % 4 == 0)
			{
				foreach (Instruction item2 in Arm64Disassembler.Disassemble(valueOrDefault.Span, _addr))
				{
					StringBuilder stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder4 = stringBuilder2;
					StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(5, 3, stringBuilder2);
					handler.AppendLiteral("  ");
					handler.AppendFormatted(item2.Addr, "X8");
					handler.AppendLiteral("  ");
					handler.AppendFormatted(item2.Mnemonic);
					handler.AppendLiteral(" ");
					handler.AppendFormatted(item2.OpStr);
					stringBuilder4.AppendLine(ref handler);
				}
			}
		}
		Preview.Text = stringBuilder.ToString();
	}

	private void OnOk(object sender, RoutedEventArgs e)
	{
		if (_bytes != null)
		{
			base.DialogResult = true;
		}
	}
}
