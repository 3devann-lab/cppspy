using System;

namespace CppSpy.Core.Licensing;

public sealed record LicenseInfo(string Key, string Tier, long IssuedAtUnix, long? ExpiresAtUnix, string MachineIdHash, string SignatureBase64)
{
	public bool IsExpired(DateTimeOffset? now = null)
	{
		long? expiresAtUnix = ExpiresAtUnix;
		if (expiresAtUnix.HasValue)
		{
			long valueOrDefault = expiresAtUnix.GetValueOrDefault();
			return (now ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds() > valueOrDefault;
		}
		return false;
	}
}
