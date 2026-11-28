namespace CppSpy.Core.Analysis;

public sealed record SecretFinding(string Category, SecretSeverity Severity, object Tag);
