using System;
using System.Security.Cryptography;
using System.Text;

namespace CppSpy.Core.Licensing;

public static class MachineId
{
	public static string Hash(string raw)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
	}
}
