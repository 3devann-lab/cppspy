using System;
using System.Security.Cryptography;
using System.Text;

namespace CppSpy.Core.Licensing;

public static class LicenseVerifier
{
	public const string PublicKeyBase64 = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEMoDwmqOVYhVFH2qL76Ad9/XoMe/Vn+cTwJCQc7NnbHmzsMSC9Hdhm/Bl1sdW2Ss9u0rKgGrFC59CaHTo1b7OKA==";

	public static string CanonicalPayload(string key, string tier, long issuedAtUnix, long? expiresAtUnix, string machineIdHash)
	{
		return $"{key}\n{tier}\n{issuedAtUnix}\n{expiresAtUnix?.ToString() ?? "-"}\n{machineIdHash}";
	}

	public static bool VerifySignature(LicenseInfo lic, string? publicKeyBase64 = null)
	{
		try
		{
			using ECDsa eCDsa = ECDsa.Create();
			eCDsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKeyBase64 ?? "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEMoDwmqOVYhVFH2qL76Ad9/XoMe/Vn+cTwJCQc7NnbHmzsMSC9Hdhm/Bl1sdW2Ss9u0rKgGrFC59CaHTo1b7OKA=="), out var _);
			byte[] bytes = Encoding.UTF8.GetBytes(CanonicalPayload(lic.Key, lic.Tier, lic.IssuedAtUnix, lic.ExpiresAtUnix, lic.MachineIdHash));
			byte[] signature = Convert.FromBase64String(lic.SignatureBase64);
			return eCDsa.VerifyData(bytes, signature, HashAlgorithmName.SHA256);
		}
		catch (Exception ex) when (((ex is FormatException || ex is CryptographicException || ex is ArgumentNullException) ? 1 : 0) != 0)
		{
			return false;
		}
	}

	public static bool IsValid(LicenseInfo lic, string? currentMachineIdHash = null, DateTimeOffset? now = null, string? publicKeyBase64 = null)
	{
		if (!VerifySignature(lic, publicKeyBase64))
		{
			return false;
		}
		if (lic.IsExpired(now))
		{
			return false;
		}
		if (currentMachineIdHash != null && !string.Equals(lic.MachineIdHash, currentMachineIdHash, StringComparison.Ordinal))
		{
			return false;
		}
		return true;
	}
}
