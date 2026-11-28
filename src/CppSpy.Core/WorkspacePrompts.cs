using System;
using System.Collections.Generic;

namespace CppSpy.Core;

public sealed record WorkspacePrompts(Func<string, string?> LocateBinary, Func<string, bool> ConfirmMismatch, Func<IReadOnlyList<string>, string?>? ChooseEntry = null);
