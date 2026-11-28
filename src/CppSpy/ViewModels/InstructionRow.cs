using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using CppSpy.Core;

namespace CppSpy.App.ViewModels;

public sealed class InstructionRow : INotifyPropertyChanged
{
	private static readonly HashSet<string> BranchMnemonics = new HashSet<string> { "b", "br", "braa", "brab", "braaz", "brabz", "cbz", "cbnz", "tbz", "tbnz" };

	private string _comment;

	private bool _isBookmarked;

	public ulong Addr { get; }

	public string AddrText { get; }

	public string BytesText { get; }

	public string Mnemonic { get; }

	public string Operands { get; }

	public InstructionKind Kind { get; }

	public bool IsPatched { get; }

	public string AutoComment { get; }

	public ulong? Target { get; }

	public string Comment
	{
		get
		{
			return _comment;
		}
		set
		{
			if (_comment != value)
			{
				_comment = value;
				Raise("Comment");
			}
		}
	}

	public bool IsBookmarked
	{
		get
		{
			return _isBookmarked;
		}
		set
		{
			if (_isBookmarked != value)
			{
				_isBookmarked = value;
				Raise("IsBookmarked");
			}
		}
	}

	public string AsmText
	{
		get
		{
			if (Operands.Length != 0)
			{
				return Mnemonic + " " + Operands;
			}
			return Mnemonic;
		}
	}

	public event PropertyChangedEventHandler? PropertyChanged;

	public InstructionRow(Instruction insn, BinaryImage image, Function fn, bool isBookmarked)
	{
		Addr = insn.Addr;
		AddrText = insn.Addr.ToString("X8");
		BytesText = string.Join(' ', insn.Bytes.Select((byte b) => b.ToString("x2")));
		Mnemonic = insn.Mnemonic;
		Operands = insn.OpStr;
		_comment = insn.Comment;
		_isBookmarked = isBookmarked;
		Kind = Classify(insn.Mnemonic);
		InstructionKind kind = Kind;
		if ((uint)(kind - 1) <= 1u)
		{
			Target = ParseDirectTarget(insn);
		}
		AutoComment = BuildAutoComment(image, fn);
		IsPatched = image.Patches.Any((Patch p) => Overlaps(image, p, insn.Addr));
	}

	private void Raise(string name)
	{
		this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
	}

	private string BuildAutoComment(BinaryImage image, Function fn)
	{
		ulong? target = Target;
		if (target.HasValue)
		{
			ulong valueOrDefault = target.GetValueOrDefault();
			if (fn.Contains(valueOrDefault) && Kind == InstructionKind.Branch)
			{
				if (valueOrDefault <= Addr)
				{
					return $"loc_{valueOrDefault:X} (up)";
				}
				return $"loc_{valueOrDefault:X}";
			}
			return image.Describe(valueOrDefault) ?? "";
		}
		foreach (XRef item in image.XRefs.From(Addr))
		{
			if (item.Kind == XRefKind.Data)
			{
				string text = image.Describe(item.Dst);
				if (text != null)
				{
					return text;
				}
			}
		}
		return "";
	}

	private static bool Overlaps(BinaryImage image, Patch p, ulong addr)
	{
		ulong? num = image.OffsetToVaddr((ulong)p.Offset);
		if (num.HasValue)
		{
			ulong valueOrDefault = num.GetValueOrDefault();
			if (addr < (ulong)((long)valueOrDefault + (long)p.Replacement.Length))
			{
				return addr + 4 > valueOrDefault;
			}
		}
		return false;
	}

	private static InstructionKind Classify(string m)
	{
		bool flag;
		switch (m)
		{
		case "ret":
		case "retaa":
		case "retab":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return InstructionKind.Return;
		}
		switch (m)
		{
		case "bl":
		case "blr":
		case "blraa":
		case "blrab":
		case "blraaz":
		case "blrabz":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return InstructionKind.Call;
		}
		if (BranchMnemonics.Contains(m) || m.StartsWith("b.", StringComparison.Ordinal))
		{
			return InstructionKind.Branch;
		}
		return InstructionKind.Plain;
	}

	private static ulong? ParseDirectTarget(Instruction insn)
	{
		int num = insn.OpStr.LastIndexOf("#0x", StringComparison.Ordinal);
		if (num < 0)
		{
			return null;
		}
		if (!ulong.TryParse(insn.OpStr.AsSpan(num + 3), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return result;
	}
}
