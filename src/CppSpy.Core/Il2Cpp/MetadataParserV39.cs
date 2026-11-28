namespace CppSpy.Core.Il2Cpp;

public static class MetadataParserV39
{
	public static Result<Il2CppMetadata> Parse(byte[] data, int version)
	{
		return Result<Il2CppMetadata>.Fail("Metadata version 39 is not supported yet.");
	}
}
