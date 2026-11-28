using System.Collections.Generic;

namespace CppSpy.Core.Analysis;

public interface IDemangler
{
	IReadOnlyList<string?> Demangle(IReadOnlyList<string> names);
}
