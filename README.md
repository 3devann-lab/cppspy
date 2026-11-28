# CppSpy

CppSpy is a Windows (WPF) tool for exploring Unity IL2CPP builds. It loads a native library or APK together with `global-metadata.dat` and gives you:

- a type/method explorer with C# pseudo-code
- disassembly, control-flow graph, and hex views
- cross-references, symbol search, and patching
- a C# scripting console
- analysis passes, such as anti-cheat detection and secret/webhook scanning

## Layout

```
CppSpy.sln
src/
  CppSpy.Core/   analysis, IL2CPP metadata parsing, decompiler (net8.0 class library)
  CppSpy/        WPF desktop app (net10.0-windows)
```

## Building

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet build CppSpy.sln
```

To produce a single, self-contained `CppSpy.exe`, as in the released build:

```bash
dotnet publish src/CppSpy -c Release -o publish
```


