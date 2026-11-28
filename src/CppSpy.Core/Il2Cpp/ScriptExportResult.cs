using System.Collections.Generic;

namespace CppSpy.Core.Il2Cpp;

public sealed record ScriptExportResult(int Count, IReadOnlyList<string> Errors);
