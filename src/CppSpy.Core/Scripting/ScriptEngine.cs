using System;
using System.Collections;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;

namespace CppSpy.Core.Scripting;

public sealed class ScriptEngine
{
	private readonly StringBuilder _output = new StringBuilder();

	private readonly ScriptGlobals _globals;

	private readonly ScriptOptions _options;

	private ScriptState<object>? _state;

	public ScriptEngine(BinaryImage image)
	{
		_globals = new ScriptGlobals(image, _output);
		_options = ScriptOptions.Default.AddReferences(typeof(BinaryImage).Assembly, typeof(Enumerable).Assembly).AddImports("System", "System.Linq", "System.Collections.Generic", "System.Text", "CppSpy.Core", "CppSpy.Core.Analysis", "CppSpy.Core.Arch");
	}

	public async Task<ScriptResult> ExecuteAsync(string code, CancellationToken ct = default(CancellationToken))
	{
		_output.Clear();
		try
		{
			ScriptState<object> state = ((_state != null) ? (await _state.ContinueWithAsync(code, _options, ct)) : (await CSharpScript.RunAsync(code, _options, _globals, typeof(ScriptGlobals), ct)));
			_state = state;
			object returnValue = _state.ReturnValue;
			if (returnValue != null)
			{
				_output.AppendLine(Format(returnValue));
			}
			return new ScriptResult(_output.ToString(), null);
		}
		catch (CompilationErrorException ex)
		{
			return new ScriptResult(_output.ToString(), string.Join(Environment.NewLine, ex.Diagnostics));
		}
		catch (Exception ex2) when (!(ex2 is OperationCanceledException))
		{
			return new ScriptResult(_output.ToString(), ex2.GetType().Name + ": " + ex2.Message);
		}
	}

	private static string Format(object v)
	{
		if (!(v is string result))
		{
			if (v is IEnumerable source)
			{
				return string.Join(Environment.NewLine, from x in source.Cast<object>().Take(200)
					select x?.ToString());
			}
			return v.ToString() ?? "";
		}
		return result;
	}
}
