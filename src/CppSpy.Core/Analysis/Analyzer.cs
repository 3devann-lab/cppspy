using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using CppSpy.Core.Arch;

namespace CppSpy.Core.Analysis;

public static class Analyzer
{
	public static void Run(BinaryImage image, IDemangler? demangler = null, CancellationToken ct = default(CancellationToken), IProgress<string>? progress = null)
	{
		progress?.Report("Finding functions...");
		image.Functions = FunctionFinder.Find(image);
		ct.ThrowIfCancellationRequested();
		progress?.Report($"Scanning strings ({image.Functions.Count:N0} functions found)...");
		image.Strings = StringScanner.Scan(image);
		ct.ThrowIfCancellationRequested();
		progress?.Report("Demangling names...");
		SymbolNaming.ApplyDemangling(image, demangler);
		progress?.Report("Building cross-references...");
		image.XRefs = XRefBuilder.Build(image, ct);
		image.JniEntries = JniDetector.Detect(image);
	}

	public static Result<BinaryImage> LoadAndAnalyze(string path, IDemangler? demangler = null, CancellationToken ct = default(CancellationToken), IProgress<string>? progress = null)
	{
		progress?.Report("Reading " + Path.GetFileName(path) + "...");
		Result<BinaryImage> result = ElfLoader.Load(path);
		if (result.IsOk)
		{
			Run(result.Value, demangler, ct, progress);
		}
		return result;
	}

	public static Result<Function> Prepare(BinaryImage image, Function fn)
	{
		Result<IReadOnlyList<Instruction>> result = Arm64Disassembler.Disassemble(image, fn);
		if (!result.IsOk)
		{
			return Result<Function>.Fail(result.Error);
		}
		if (fn.BasicBlocks.Count == 0)
		{
			BasicBlockBuilder.Build(fn);
		}
		return Result<Function>.Ok(fn);
	}
}
