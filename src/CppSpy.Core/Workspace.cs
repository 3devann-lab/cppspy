using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CppSpy.Core.Analysis;
using CppSpy.Core.Decompiler;
using CppSpy.Core.Il2Cpp;
using CppSpy.Core.Scripting;

namespace CppSpy.Core;

public sealed class Workspace : IDisposable
{
	public const string MetaIl2CppMetadata = "il2cpp_metadata";

	private const long InstructionIndexLimit = 25165824L;

	private SearchIndex? _search;

	private ScriptEngine? _scriptEngine;

	private bool _edited;

	private CSharpWriter? _writer;

	private CSharpOptions? _csOptions;

	private MethodDecompiler? _decompiler;

	public BinaryImage Image { get; }

	public Project Project { get; private set; }

	public string? ArchivePath { get; private set; }

	public string? MetadataPath { get; private set; }

	public byte[]? MetadataBytes { get; private set; }

	public MetadataRecoveryReport? MetadataRecovery { get; private set; }

	public bool NeedsMetadata
	{
		get
		{
			if (Il2CppLocator.LooksLikeIl2Cpp(Image))
			{
				return Image.Il2Cpp == null;
			}
			return false;
		}
	}

	public Il2CppProgram? Il2Cpp => Image.Il2Cpp;

	public bool HasUnsavedChanges
	{
		get
		{
			if (Project.FilePath == null)
			{
				return _edited;
			}
			return false;
		}
	}

	public ScriptEngine ScriptEngine => _scriptEngine ?? (_scriptEngine = new ScriptEngine(Image));

	public SearchIndex? Search => _search;

	public bool SearchReady => _search != null;

	public CSharpOptions CSharpOptions
	{
		get
		{
			CSharpOptions cSharpOptions = _csOptions;
			if (cSharpOptions == null)
			{
				CSharpOptions obj = new CSharpOptions
				{
					BodyWriter = (MethodInfo m, SourceBuilder sb, CSharpWriter w) => Decompiler?.WriteBody(m, sb, w) ?? false
				};
				CSharpOptions cSharpOptions2 = obj;
				_csOptions = obj;
				cSharpOptions = cSharpOptions2;
			}
			return cSharpOptions;
		}
	}

	public MethodDecompiler? Decompiler
	{
		get
		{
			Il2CppProgram il2Cpp = Il2Cpp;
			if (il2Cpp == null)
			{
				return null;
			}
			if (_decompiler == null || _decompiler.Program != il2Cpp)
			{
				_decompiler = new MethodDecompiler(il2Cpp);
			}
			return _decompiler;
		}
	}

	public CSharpWriter? CSharp
	{
		get
		{
			object obj;
			if (Il2Cpp != null)
			{
				obj = _writer;
				if (obj == null)
				{
					return _writer = new CSharpWriter(Il2Cpp, CSharpOptions);
				}
			}
			else
			{
				obj = null;
			}
			return (CSharpWriter?)obj;
		}
	}

	public event Action? SearchIndexed;

	private Workspace(BinaryImage image, Project project)
	{
		Image = image;
		Project = project;
		project.Changed += delegate
		{
			_edited = true;
		};
	}

	public void ResetWriter()
	{
		_writer = null;
	}

	public void DetachMetadata()
	{
		Image.Il2Cpp = null;
		MetadataRecovery = null;
		MetadataPath = null;
		MetadataBytes = null;
		_writer = null;
		_decompiler = null;
		_search?.Dispose();
		_search = null;
	}

	public static async Task<Result<Workspace>> OpenAsync(string path, WorkspacePrompts prompts, CancellationToken ct = default(CancellationToken), IProgress<string>? progress = null)
	{
		if (path.EndsWith(".cppspy", StringComparison.OrdinalIgnoreCase))
		{
			return await OpenProjectAsync(path, prompts, ct, progress);
		}
		if (ApkArchive.IsArchivePath(path))
		{
			return await OpenArchiveAsync(path, null, prompts, ct, null, progress);
		}
		return await OpenBinaryAsync(path, prompts, ct, progress);
	}

	private static async Task<Result<Workspace>> OpenBinaryAsync(string path, WorkspacePrompts prompts, CancellationToken ct, IProgress<string>? progress)
	{
		Result<BinaryImage> result = await Task.Run(() => Analyzer.LoadAndAnalyze(path, CppFiltDemangler.TryCreate(), ct, progress), ct);
		if (!result.IsOk)
		{
			return Result<Workspace>.Fail(result.Error);
		}
		BinaryImage value = result.Value;
		Project project = TryOpenSibling(path + ".cppspy", value, prompts);
		return await FinishAsync(value, project ?? CppSpy.Core.Project.Create(value).Unwrap(), null, ct, null, null, progress);
	}

	private static async Task<Result<Workspace>> OpenArchiveAsync(string archivePath, string? entry, WorkspacePrompts prompts, CancellationToken ct, Project? project = null, IProgress<string>? progress = null)
	{
		Result<ApkArchive> result = ApkArchive.Open(archivePath);
		if (!result.IsOk)
		{
			return Result<Workspace>.Fail(result.Error);
		}
		using ApkArchive zip = result.Value;
		if (entry == null)
		{
			entry = zip.DefaultLibrary();
		}
		if (entry == null)
		{
			IReadOnlyList<string> readOnlyList = zip.NativeLibraries();
			if (readOnlyList.Count == 0)
			{
				return Result<Workspace>.Fail("The archive contains no arm64-v8a native libraries.");
			}
			entry = prompts.ChooseEntry?.Invoke(readOnlyList);
			if (entry == null)
			{
				return Result<Workspace>.Fail("Cancelled.");
			}
		}
		byte[] so = zip.Read(entry);
		if (so == null)
		{
			return Result<Workspace>.Fail("'" + entry + "' not found in the archive.");
		}
		string metaEntry = (Il2CppLocator.LooksLikeIl2CppName(entry) ? zip.MetadataEntry() : null);
		byte[] meta = ((metaEntry == null) ? null : zip.Read(metaEntry));
		string display = archivePath + "!/" + entry;
		Result<BinaryImage> result2 = await Task.Run(delegate
		{
			Result<BinaryImage> result3 = ElfLoader.Load(so, display);
			if (result3.IsOk)
			{
				Analyzer.Run(result3.Value, CppFiltDemangler.TryCreate(), ct, progress);
			}
			return result3;
		}, ct);
		if (!result2.IsOk)
		{
			return Result<Workspace>.Fail(result2.Error);
		}
		BinaryImage value = result2.Value;
		string siblingPath = archivePath + "." + Path.GetFileName(entry) + ".cppspy";
		if (project != null && !project.Matches(value) && !prompts.ConfirmMismatch("This project was created for a different build of the library (SHA-256 differs).\nAddresses may not line up. Open it anyway?"))
		{
			project.Dispose();
			return Result<Workspace>.Fail("Project cancelled: binary does not match.");
		}
		if (project == null)
		{
			project = TryOpenSibling(siblingPath, value, prompts) ?? CppSpy.Core.Project.Create(value).Unwrap();
		}
		return await FinishAsync(value, project, archivePath, ct, meta, (metaEntry == null) ? null : (archivePath + "!/" + metaEntry), progress);
	}

	private static Project? TryOpenSibling(string siblingPath, BinaryImage image, WorkspacePrompts prompts)
	{
		if (!File.Exists(siblingPath))
		{
			return null;
		}
		Result<Project> result = CppSpy.Core.Project.Open(siblingPath);
		if (!result.IsOk)
		{
			return null;
		}
		Project value = result.Value;
		if (!value.Matches(image) && !prompts.ConfirmMismatch("'" + Path.GetFileName(siblingPath) + "' was created for a different build of this file.\nLoad its comments, renames and patches anyway?"))
		{
			value.Dispose();
			return null;
		}
		return value;
	}

	private static async Task<Result<Workspace>> OpenProjectAsync(string path, WorkspacePrompts prompts, CancellationToken ct, IProgress<string>? progress)
	{
		Result<Project> result = CppSpy.Core.Project.Open(path);
		if (!result.IsOk)
		{
			return Result<Workspace>.Fail(result.Error);
		}
		Project project = result.Value;
		string binary = project.BinaryPath;
		int num = binary.IndexOf("!/", StringComparison.Ordinal);
		if (num > 0)
		{
			string text = binary.Substring(0, num);
			string entry = binary.Substring(num + 2);
			if (!File.Exists(text))
			{
				string text2 = prompts.LocateBinary("The archive for this project was not found:\n" + PathDisplay.Mask(text) + "\n\nLocate it?");
				if (text2 == null)
				{
					project.Dispose();
					return Result<Workspace>.Fail("Project cancelled: archive not found.");
				}
				text = text2;
			}
			return await OpenArchiveAsync(text, entry, prompts, ct, project, progress);
		}
		if (!File.Exists(binary))
		{
			string text3 = prompts.LocateBinary("The binary for this project was not found:\n" + PathDisplay.Mask(binary) + "\n\nLocate it?");
			if (text3 == null)
			{
				project.Dispose();
				return Result<Workspace>.Fail("Project cancelled: binary not found.");
			}
			binary = text3;
		}
		Result<BinaryImage> result2 = await Task.Run(() => Analyzer.LoadAndAnalyze(binary, CppFiltDemangler.TryCreate(), ct, progress), ct);
		if (!result2.IsOk)
		{
			project.Dispose();
			return Result<Workspace>.Fail(result2.Error);
		}
		BinaryImage value = result2.Value;
		if (!project.Matches(value) && !prompts.ConfirmMismatch("This project was created for a different build of the binary (SHA-256 differs).\nAddresses may not line up. Open it anyway?"))
		{
			project.Dispose();
			return Result<Workspace>.Fail("Project cancelled: binary does not match.");
		}
		return await FinishAsync(value, project, null, ct, null, null, progress);
	}

	private static async Task<Result<Workspace>> FinishAsync(BinaryImage image, Project project, string? archivePath, CancellationToken ct, byte[]? archiveMetadata = null, string? archiveMetadataName = null, IProgress<string>? progress = null)
	{
		Workspace ws = new Workspace(image, project)
		{
			ArchivePath = archivePath
		};
		if (Il2CppLocator.LooksLikeIl2Cpp(image))
		{
			string meta = project.GetMeta("il2cpp_metadata");
			if (archiveMetadata != null)
			{
				if (!(await ws.AttachMetadataAsync(archiveMetadata, archiveMetadataName ?? "global-metadata.dat", ct, progress)).IsOk)
				{
					ws.MetadataPath = archiveMetadataName ?? "global-metadata.dat";
					ws.MetadataBytes = (byte[])archiveMetadata.Clone();
				}
			}
			else if (meta != null && File.Exists(meta))
			{
				await ws.AttachMetadataFileAsync(meta, ct, progress);
			}
			else if (!image.Path.Contains("!/"))
			{
				string text = Il2CppLocator.FindMetadata(image.Path);
				if (text != null)
				{
					await ws.AttachMetadataFileAsync(text, ct, progress);
				}
			}
		}
		project.ApplyTo(image);
		if (image.Patches.Count > 0)
		{
			image.XRefs = XRefBuilder.Build(image);
		}
		ws._edited = false;
		return Result<Workspace>.Ok(ws);
	}

	public Task<Result<ApplyStats>> AttachMetadataFileAsync(string path, CancellationToken ct = default(CancellationToken), IProgress<string>? progress = null)
	{
		byte[] data;
		try
		{
			data = File.ReadAllBytes(path);
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
			return Task.FromResult(Result<ApplyStats>.Fail("Cannot read '" + path + "': " + ex.Message));
		}
		return AttachMetadataAsync(data, path, ct, progress);
	}

	public async Task<Result<ApplyStats>> AttachMetadataAsync(byte[] data, string displayPath, CancellationToken ct = default(CancellationToken), IProgress<string>? progress = null)
	{
		Result<ApplyStats> result = await Task.Run(delegate
		{
			progress?.Report("Reading global-metadata.dat...");
			Result<Il2CppMetadata> result2 = MetadataParser.Parse(data);
			if (!result2.IsOk)
			{
				return Result<ApplyStats>.Fail(result2.Error);
			}
			progress?.Report($"Locating IL2CPP registration tables ({result2.Value.Types.Length:N0} types, {result2.Value.Methods.Length:N0} methods)...");
			Result<Il2CppProgram> result3 = Il2CppProgram.Build(Image, result2.Value);
			if (!result3.IsOk)
			{
				return Result<ApplyStats>.Fail(result3.Error);
			}
			progress?.Report("Naming managed methods...");
			ApplyStats applyStats = Il2CppApplier.Apply(Image, result3.Value);
			if (applyStats.FunctionsCreated > 0)
			{
				progress?.Report("Rebuilding cross-references...");
				Image.XRefs = XRefBuilder.Build(Image, ct);
			}
			return Result<ApplyStats>.Ok(applyStats);
		}, ct);
		if (result.IsOk)
		{
			MetadataPath = displayPath;
			MetadataBytes = (byte[])data.Clone();
			_writer = null;
			Project.SetMeta("il2cpp_metadata", displayPath);
			_search?.Dispose();
			_search = null;
		}
		return result;
	}

	public void MarkMetadataRecovered(MetadataRecoveryReport report)
	{
		MetadataRecovery = report;
	}

	public async Task BuildSearchIndexAsync(bool? includeInstructions = null)
	{
		long num = Image.Sections.Where((Section s) => s.IsExec && s.HasFileData).Sum((Section s) => (long)s.Size);
		bool instructions = includeInstructions ?? (num <= 25165824);
		SearchIndex search = await Task.Run(delegate
		{
			SearchIndex searchIndex = new SearchIndex();
			searchIndex.Build(Image, instructions);
			return searchIndex;
		});
		_search?.Dispose();
		_search = search;
		this.SearchIndexed?.Invoke();
	}

	public Result<bool> SaveProjectAs(string path)
	{
		Result<bool> result = Project.SaveAs(path);
		if (result.IsOk)
		{
			_edited = false;
		}
		return result;
	}

	public void SetComment(ulong addr, string? text)
	{
		text = (string.IsNullOrWhiteSpace(text) ? null : text.Trim());
		Project.SetComment(addr, text);
		if (text == null)
		{
			Image.Comments.Remove(addr);
		}
		else
		{
			Image.Comments[addr] = text;
		}
		Function function = Image.FunctionAt(addr);
		if (function != null && function.IsDisassembled)
		{
			foreach (Instruction item in function.Instructions.Where((Instruction i) => i.Addr == addr))
			{
				item.Comment = text ?? "";
			}
		}
		if (text != null)
		{
			_search?.Add(HitKind.Comment, addr, text);
		}
	}

	public void RenameFunction(Function fn, string? newName)
	{
		newName = ((string.IsNullOrWhiteSpace(newName) || newName == fn.Name) ? null : newName.Trim());
		Project.SetRename(fn.Name, newName);
		fn.UserName = newName;
		if (newName != null)
		{
			_search?.Add(HitKind.Symbol, fn.Addr, newName);
		}
	}

	public bool IsBookmarked(ulong addr)
	{
		return Project.Bookmarks().Any((Bookmark b) => b.Addr == addr);
	}

	public bool ToggleBookmark(ulong addr, string label)
	{
		if (IsBookmarked(addr))
		{
			Project.RemoveBookmark(addr);
			return false;
		}
		Project.SetBookmark(addr, label);
		return true;
	}

	public Result<Patch> PatchBytes(ulong addr, byte[] bytes)
	{
		ulong? num = Image.VaddrToOffset(addr);
		if (num.HasValue)
		{
			ulong valueOrDefault = num.GetValueOrDefault();
			Result<Patch> result = Patcher.Apply(Image, (long)valueOrDefault, bytes);
			if (result.IsOk)
			{
				AfterPatch(result.Value);
			}
			return result;
		}
		return Result<Patch>.Fail($"Address 0x{addr:X} is not mapped in the file.");
	}

	public Result<Patch> PatchAssembly(ulong addr, string asm)
	{
		Result<Patch> result = Patcher.PatchAssembly(Image, addr, asm);
		if (result.IsOk)
		{
			AfterPatch(result.Value);
		}
		return result;
	}

	public void RevertAllPatches()
	{
		foreach (Patch item in Image.Patches.ToList())
		{
			Patcher.Revert(Image, item);
			Project.RemovePatch(item.Offset);
		}
		Image.XRefs = XRefBuilder.Build(Image);
	}

	private void AfterPatch(Patch patch)
	{
		Project.SetPatch(patch);
		Image.XRefs = XRefBuilder.Build(Image);
	}

	public void Dispose()
	{
		_search?.Dispose();
		Project.Dispose();
	}
}
