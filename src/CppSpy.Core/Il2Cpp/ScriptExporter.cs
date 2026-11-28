using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using CppSpy.Core.Decompiler;

namespace CppSpy.Core.Il2Cpp;

public static class ScriptExporter
{
	private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

	public static Result<ScriptExportResult> ExportScripts(Il2CppProgram p, MethodDecompiler dec, IReadOnlyList<int> typeDefs, string destFolder, bool includeBodies, IProgress<string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		if (typeDefs.Count == 0)
		{
			return Result<ScriptExportResult>.Fail("No scripts to export.");
		}
		try
		{
			Directory.CreateDirectory(destFolder);
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) ? 1 : 0) != 0)
		{
			return Result<ScriptExportResult>.Fail(ex.Message);
		}
		CSharpWriter cSharpWriter = new CSharpWriter(p, new CSharpOptions
		{
			Annotations = true,
			ShowAccessorMethods = true,
			BodyWriter = (includeBodies ? ((Func<MethodInfo, SourceBuilder, CSharpWriter, bool>)((MethodInfo m, SourceBuilder sb, CSharpWriter w) => dec.WriteBody(m, sb, w))) : null)
		});
		CppWriter cppWriter = new CppWriter(p, dec);
		HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		int num = 0;
		int num2 = 0;
		dec.BeginDocument(TimeSpan.FromMinutes(10.0), 262144);
		try
		{
			foreach (int typeDef in typeDefs)
			{
				ct.ThrowIfCancellationRequested();
				num++;
				string text = UniqueName(used, FileNameFor(p, typeDef));
				try
				{
					SourceDoc sourceDoc = cSharpWriter.WriteType(typeDef);
					File.WriteAllText(Path.Combine(destFolder, text + ".cs"), sourceDoc.Text, Utf8NoBom);
					SourceDoc sourceDoc2 = cppWriter.WriteType(typeDef, includeBodies);
					File.WriteAllText(Path.Combine(destFolder, text + ".cpp"), sourceDoc2.Text, Utf8NoBom);
					num2++;
				}
				catch (Exception ex2) when (((ex2 is InvalidOperationException || ex2 is ArgumentException || ex2 is KeyNotFoundException || ex2 is IndexOutOfRangeException || ex2 is NullReferenceException || ex2 is IOException || ex2 is UnauthorizedAccessException) ? 1 : 0) != 0)
				{
					list.Add(p.TypeName(typeDef) + ": " + ex2.Message);
				}
				if (num % 25 == 0)
				{
					progress?.Report($"Exporting scripts... {num:N0} / {typeDefs.Count:N0}");
				}
			}
		}
		finally
		{
			dec.EndDocument();
		}
		return Result<ScriptExportResult>.Ok(new ScriptExportResult(num2, list));
	}

	private static string FileNameFor(Il2CppProgram p, int typeDef)
	{
		string text = TypeTable.StripArity(p.Types[typeDef].RawName);
		char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
		foreach (char oldChar in invalidFileNameChars)
		{
			text = text.Replace(oldChar, '_');
		}
		if (text.Length != 0)
		{
			return text;
		}
		return "_";
	}

	private static string UniqueName(HashSet<string> used, string name)
	{
		if (used.Add(name))
		{
			return name;
		}
		int num = 2;
		while (!used.Add($"{name}_{num}"))
		{
			num++;
		}
		return $"{name}_{num}";
	}
}
