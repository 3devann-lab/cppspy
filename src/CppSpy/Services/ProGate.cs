using System.Threading.Tasks;
using CppSpy.Core.Licensing;

namespace CppSpy.App.Services;

public static class ProGate
{
	public static LicenseInfo? Current { get; private set; }

	public static bool IsPro => true;

	public static ActivationClient.CheckResult? LastCheck { get; private set; }

	static ProGate()
	{
		Current = LicenseStore.Load();
	}

	public static async Task CheckInAsync()
	{
		Current = null;
	}

	public static void Deactivate()
	{
		LicenseStore.Clear();
		LicenseStore.SaveRequestedUsername("");
		Current = null;
		LastCheck = null;
	}

	public static async Task<ActivationClient.CheckResult> CheckInAsAsync(string username)
	{
		ActivationClient.CheckResult checkResult = (LastCheck = await ActivationClient.CheckAsync(username));
		if (checkResult.Status == ActivationClient.Status.Approved)
		{
			LicenseInfo license = checkResult.License;
			if ((object)license != null)
			{
				LicenseStore.Save(license);
				Current = license;
				goto IL_00aa;
			}
		}
		LicenseStore.Clear();
		Current = null;
		goto IL_00aa;
		IL_00aa:
		return checkResult;
	}
}
