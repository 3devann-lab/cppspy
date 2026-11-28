using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CppSpy.Core;
using CppSpy.Core.Licensing;

namespace CppSpy.App.Services;

public static class ActivationClient
{
	public enum Status
	{
		Pending,
		Approved,
		Denied,
		Revoked,
		NotFound
	}

	public sealed record CheckResult(Status Status, LicenseInfo? License, string? Reason);

	public const string BaseUrl = "https://cppspy-activation.rc5803023-3fc.workers.dev";

	public static async Task<Result<string>> RequestAccessAsync(string username, CancellationToken ct = default(CancellationToken))
	{
		using HttpClient http = new HttpClient
		{
			Timeout = TimeSpan.FromSeconds(15L)
		};
		HttpResponseMessage resp;
		try
		{
			resp = await http.PostAsJsonAsync("https://cppspy-activation.rc5803023-3fc.workers.dev/request", new
			{
				username = username,
				hwid = LicenseStore.CurrentMachineIdHash(),
				devicePublicKey = DeviceKey.PublicKeyBase64()
			}, ct);
		}
		catch (Exception ex) when (((ex is HttpRequestException || ex is TaskCanceledException) ? 1 : 0) != 0)
		{
			return Result<string>.Fail("Couldn't reach the access server. Check your internet connection and try again.");
		}
		string body = await resp.Content.ReadAsStringAsync(ct);
		if (resp.IsSuccessStatusCode)
		{
			return Result<string>.Ok("pending");
		}
		return Result<string>.Fail(TryReadError(body) ?? $"Request failed ({resp.StatusCode}).");
	}

	public static async Task<CheckResult> CheckAsync(string username, CancellationToken ct = default(CancellationToken))
	{
		string hwid = LicenseStore.CurrentMachineIdHash();
		var (timestamp, deviceSignatureBase) = DeviceKey.Sign(username);
		using HttpClient http = new HttpClient
		{
			Timeout = TimeSpan.FromSeconds(15L)
		};
		HttpResponseMessage httpResponseMessage;
		try
		{
			httpResponseMessage = await http.PostAsJsonAsync("https://cppspy-activation.rc5803023-3fc.workers.dev/check", new
			{
				username = username,
				hwid = hwid,
				timestamp = timestamp,
				deviceSignatureBase64 = deviceSignatureBase
			}, ct);
		}
		catch (Exception ex) when (((ex is HttpRequestException || ex is TaskCanceledException) ? 1 : 0) != 0)
		{
			return new CheckResult(Status.Revoked, null, "offline");
		}
		string text = await httpResponseMessage.Content.ReadAsStringAsync(ct);
		using JsonDocument jsonDocument = TryParse(text);
		JsonElement s;
		string text2 = ((jsonDocument != null && jsonDocument.RootElement.TryGetProperty("status", out s)) ? s.GetString() : null);
		JsonElement r;
		string reason = ((jsonDocument != null && jsonDocument.RootElement.TryGetProperty("reason", out r)) ? r.GetString() : null);
		switch (text2)
		{
		case "pending":
			return new CheckResult(Status.Pending, null, null);
		case "denied":
			return new CheckResult(Status.Denied, null, null);
		case "revoked":
			return new CheckResult(Status.Revoked, null, reason);
		default:
		{
			if (text2 != "approved")
			{
				return new CheckResult(Status.NotFound, null, null);
			}
			LicenseInfo licenseInfo;
			try
			{
				licenseInfo = JsonSerializer.Deserialize<LicenseInfo>(text, new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				});
			}
			catch (JsonException)
			{
				return new CheckResult(Status.Revoked, null, "bad response");
			}
			if ((object)licenseInfo == null || !LicenseVerifier.IsValid(licenseInfo, hwid))
			{
				return new CheckResult(Status.Revoked, null, "signature invalid");
			}
			return new CheckResult(Status.Approved, licenseInfo, null);
		}
		}
	}

	private static JsonDocument? TryParse(string body)
	{
		try
		{
			return JsonDocument.Parse(body);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static string? TryReadError(string body)
	{
		using JsonDocument jsonDocument = TryParse(body);
		JsonElement value;
		return (jsonDocument != null && jsonDocument.RootElement.TryGetProperty("error", out value)) ? value.GetString() : null;
	}
}
