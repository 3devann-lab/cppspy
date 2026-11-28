using System.Collections.Generic;
using System.Text.RegularExpressions;
using CppSpy.Core.Explorer;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Analysis;

public static class SecretScanner
{
	private static readonly (string Category, SecretSeverity Severity, Regex Pattern)[] Rules = new(string, SecretSeverity, Regex)[9]
	{
		("Discord webhook", SecretSeverity.High, new Regex("https?://(?:canary\\.|ptb\\.)?discord(?:app)?\\.com/api/webhooks/\\d+/[\\w-]+", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
		("Slack webhook", SecretSeverity.High, new Regex("https://hooks\\.slack\\.com/services/[\\w/]+", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
		("Slack token", SecretSeverity.High, new Regex("\\bxox[baprs]-[0-9A-Za-z-]{10,}\\b", RegexOptions.Compiled)),
		("AWS access key", SecretSeverity.High, new Regex("\\bAKIA[0-9A-Z]{16}\\b", RegexOptions.Compiled)),
		("Google/Firebase API key", SecretSeverity.High, new Regex("\\bAIza[0-9A-Za-z_-]{35}\\b", RegexOptions.Compiled)),
		("Stripe key", SecretSeverity.High, new Regex("\\b[sp]k_(live|test)_[0-9A-Za-z]{10,}\\b", RegexOptions.Compiled)),
		("Private key", SecretSeverity.High, new Regex("-----BEGIN (RSA |EC |OPENSSH |DSA )?PRIVATE KEY-----", RegexOptions.Compiled)),
		("JSON Web Token", SecretSeverity.Medium, new Regex("\\beyJ[A-Za-z0-9_-]{10,}\\.[A-Za-z0-9_-]{10,}\\.[A-Za-z0-9_-]{10,}\\b", RegexOptions.Compiled)),
		("Webhook-looking URL", SecretSeverity.Medium, new Regex("https?://[^\\s\"']*webhook[^\\s\"']*", RegexOptions.IgnoreCase | RegexOptions.Compiled))
	};

	public static List<SecretFinding> Scan(BinaryImage image)
	{
		List<SecretFinding> list = new List<SecretFinding>();
		Il2CppProgram il2Cpp = image.Il2Cpp;
		if (il2Cpp != null)
		{
			int num = il2Cpp.Meta.StringLiterals.Length;
			for (int i = 0; i < num; i++)
			{
				Match(il2Cpp.Meta.GetStringLiteral(i), new LiteralTag(i), list);
			}
		}
		foreach (DetectedString @string in image.Strings)
		{
			Match(@string.Text, @string, list);
		}
		return list;
	}

	private static void Match(string text, object tag, List<SecretFinding> found)
	{
		if (text.Length < 8)
		{
			return;
		}
		(string, SecretSeverity, Regex)[] rules = Rules;
		for (int i = 0; i < rules.Length; i++)
		{
			(string, SecretSeverity, Regex) tuple = rules[i];
			var (category, severity, _) = tuple;
			if (tuple.Item3.IsMatch(text))
			{
				found.Add(new SecretFinding(category, severity, tag));
				break;
			}
		}
	}
}
