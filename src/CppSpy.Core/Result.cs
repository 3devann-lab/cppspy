using System;

namespace CppSpy.Core;

public readonly record struct Result<T>
{
	public T? Value { get; }

	public string? Error { get; }

	public bool IsOk => Error == null;

	private Result(T? value, string? error)
	{
		Value = value;
		Error = error;
	}

	public static Result<T> Ok(T value)
	{
		return new Result<T>(value, null);
	}

	public static Result<T> Fail(string error)
	{
		return new Result<T>(default(T), error);
	}

	public T Unwrap()
	{
		if (Error != null)
		{
			throw new InvalidOperationException(Error);
		}
		return Value;
	}
}
