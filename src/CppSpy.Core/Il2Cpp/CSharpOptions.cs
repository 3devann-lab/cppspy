using System;
using System.Collections.Generic;

namespace CppSpy.Core.Il2Cpp;

public sealed class CSharpOptions
{
	public bool Annotations { get; set; } = true;

	public bool EmitUsings { get; set; } = true;

	public bool EmitHeader { get; set; } = true;

	public bool ShowAccessorMethods { get; set; }

	public Func<MethodInfo, IReadOnlyList<string>?>? BodyProvider { get; set; }

	public Func<MethodInfo, SourceBuilder, CSharpWriter, bool>? BodyWriter { get; set; }
}
