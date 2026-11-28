using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CppSpy.Core;
using CppSpy.Core.Analysis;
using CppSpy.Core.Decompiler;
using CppSpy.Core.Il2Cpp;
using CppSpy.Core.Scripting;

namespace CppSpy.App.Services;

public static class ProApiClient
{
	private sealed record SecretFindingDto(string Category, string Severity, string Kind, int? Index, ulong? Addr);

	private sealed record SecretsScanResponse(List<SecretFindingDto> Findings);

	private sealed record AntiCheatScanResponse(List<AntiCheatFinding> Findings);

	private sealed record SessionOpenResponse(Guid SessionId);

	private sealed record ScriptRunResponse(string Output, string? Error);

	private sealed record RepairMetadataResponse(string Data, RepairReport Report);

	private sealed record RepairReport(List<string> Notes, bool Recovered);

	public const string BaseUrl = "https://cppspy-pro.fly.dev";

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = Timeout.InfiniteTimeSpan
	};

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true
	};

	private static string? _lastError;

	private static readonly ConditionalWeakTable<Workspace, StrongBox<Guid?>> Sessions = new ConditionalWeakTable<Workspace, StrongBox<Guid?>>();

	public static string? LastError => Volatile.Read(in _lastError);

	private static void SetLastError(string? message)
	{
		Volatile.Write(ref _lastError, message);
	}

	public static void SetLastErrorForUi(string message)
	{
		SetLastError(message);
	}

	private static async Task<MultipartFormDataContent?> BuildUploadAsync(Workspace ws, CancellationToken ct)
	{
		SetLastError(null);
		return null;
	}

	public static async Task<List<SecretFinding>?> SecretsScanAsync(Workspace ws, CancellationToken ct = default(CancellationToken))
	{
		SetLastError(null);
		return SecretScanner.Scan(ws.Image);
	}

	public static async Task<List<AntiCheatFinding>?> AntiCheatScanAsync(Workspace ws, IReadOnlyList<int> typeDefs, IProgress<string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		SetLastError(null);
		Il2CppProgram program = ws.Il2Cpp;
		if (program != null)
		{
			MethodDecompiler dec = ws.Decompiler;
			if (dec != null)
			{
				return await Task.Run(() => AntiCheatScanner.Scan(program, dec, typeDefs, progress, ct), ct);
			}
		}
		return new List<AntiCheatFinding>();
	}

	private static async Task<Guid?> OpenSessionAsync(Workspace ws, CancellationToken ct)
	{
		StrongBox<Guid?> box = Sessions.GetOrCreateValue(ws);
		Guid? value = box.Value;
		if (value.HasValue)
		{
			return value.GetValueOrDefault();
		}
		using MultipartFormDataContent form = await BuildUploadAsync(ws, ct);
		if (form == null)
		{
			return null;
		}
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
		timeout.CancelAfter(TimeSpan.FromMinutes(5L));
		HttpResponseMessage httpResponseMessage;
		try
		{
			httpResponseMessage = await Http.PostAsync("https://cppspy-pro.fly.dev/pro/session/open", form, timeout.Token);
		}
		catch (Exception ex) when (((ex is HttpRequestException || ex is TaskCanceledException || ex is IOException) ? 1 : 0) != 0)
		{
			SetLastError(ex.Message);
			return null;
		}
		if (!httpResponseMessage.IsSuccessStatusCode)
		{
			SetLastError(await ReadErrorAsync(httpResponseMessage, ct));
			return null;
		}
		SetLastError(null);
		SessionOpenResponse sessionOpenResponse;
		try
		{
			sessionOpenResponse = await httpResponseMessage.Content.ReadFromJsonAsync<SessionOpenResponse>(Json, ct);
		}
		catch (JsonException)
		{
			return null;
		}
		if ((object)sessionOpenResponse == null)
		{
			return null;
		}
		box.Value = sessionOpenResponse.SessionId;
		SetLastError(null);
		return sessionOpenResponse.SessionId;
	}

	public static async Task<(string Output, string? Error)?> RunScriptAsync(Workspace ws, string code, CancellationToken ct = default(CancellationToken))
	{
		SetLastError(null);
		ScriptResult scriptResult = await ws.ScriptEngine.ExecuteAsync(code, ct);
		return (scriptResult.Output, scriptResult.Error);
	}

	private static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
	{
		string text = await response.Content.ReadAsStringAsync(ct);
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(text);
			if (jsonDocument.RootElement.TryGetProperty("error", out var value))
			{
				string text2 = value.GetString();
				if (text2 != null && text2.Length > 0)
				{
					return $"CPPSpy Pro returned HTTP {response.StatusCode}: {text2}";
				}
			}
		}
		catch (JsonException)
		{
		}
		return $"CPPSpy Pro returned HTTP {response.StatusCode}: {text}";
	}

	public static async Task<(byte[] Data, MetadataRecoveryReport Report)?> RepairMetadataAsync(byte[] metadataBytes, CancellationToken ct = default(CancellationToken))
	{
		SetLastError(null);
		Result<(byte[], MetadataRecoveryReport)> result = await Task.Run(() => MetadataRecovery.Recover(metadataBytes), ct);
		if (!result.IsOk)
		{
			SetLastError(result.Error);
			return null;
		}
		return result.Value;
	}
}
