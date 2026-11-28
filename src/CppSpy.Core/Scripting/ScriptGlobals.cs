using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using CppSpy.Core.Arch;
using CppSpy.Core.Decompiler;

namespace CppSpy.Core.Scripting;

public sealed class ScriptGlobals
{
	private readonly StringBuilder _out;

	public BinaryImage Image { get; }

	public ScriptGlobals(BinaryImage image, StringBuilder output)
	{
		Image = image;
		_out = output;
	}

	public void Print(object? value)
	{
		_out.AppendLine(value?.ToString() ?? "null");
	}

	public Function? Fn(string name)
	{
		return Image.Functions.FirstOrDefault((Function f) => f.Name == name || f.DisplayName == name);
	}

	public Function? Fn(ulong addr)
	{
		return Image.FunctionAt(addr);
	}

	public IReadOnlyList<Instruction> Disasm(Function fn)
	{
		return Arm64Disassembler.Disassemble(Image, fn).Unwrap();
	}

	public IReadOnlyList<XRef> XRefsTo(ulong addr)
	{
		return Image.XRefs.To(addr);
	}

	public string Pseudo(Function fn)
	{
		Arm64Disassembler.Disassemble(Image, fn);
		return PseudoC.Generate(Image, fn);
	}

	public IEnumerable<DetectedString> FindStrings(string text)
	{
		return Image.Strings.Where((DetectedString s) => s.Text.Contains(text, StringComparison.OrdinalIgnoreCase));
	}
}
