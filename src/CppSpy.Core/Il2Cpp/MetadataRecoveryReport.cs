using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Il2Cpp;

public sealed class MetadataRecoveryReport
{
	public List<string> Notes { get; init; } = new List<string>();

	public bool Recovered { get; set; }

	public string Summary
	{
		get
		{
			if (!Recovered)
			{
				return "Metadata is standard.";
			}
			return "Obfuscated metadata was repaired: " + string.Join("; ", Notes.Take(3));
		}
	}

	public void Add(string note)
	{
		Notes.Add(note);
	}
}
