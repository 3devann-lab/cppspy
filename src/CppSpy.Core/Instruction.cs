namespace CppSpy.Core;

public sealed record Instruction(ulong Addr, byte[] Bytes, string Mnemonic, string OpStr)
{
	public string Comment { get; set; } = "";
}
