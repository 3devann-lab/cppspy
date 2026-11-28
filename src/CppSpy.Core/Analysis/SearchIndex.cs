using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using CppSpy.Core.Arch;
using Microsoft.Data.Sqlite;

namespace CppSpy.Core.Analysis;

public sealed class SearchIndex : IDisposable
{
	private readonly SqliteConnection _db;

	public bool InstructionsIndexed { get; private set; }

	public SearchIndex()
	{
		_db = new SqliteConnection("Data Source=:memory:");
		_db.Open();
		using SqliteCommand sqliteCommand = _db.CreateCommand();
		sqliteCommand.CommandText = "CREATE VIRTUAL TABLE idx USING fts5(kind UNINDEXED, addr UNINDEXED, text, tokenize='trigram');";
		sqliteCommand.ExecuteNonQuery();
	}

	public void Build(BinaryImage image, bool includeInstructions = true, CancellationToken ct = default(CancellationToken))
	{
		lock (_db)
		{
			using SqliteTransaction sqliteTransaction = _db.BeginTransaction();
			using SqliteCommand cmd = Prepare(sqliteTransaction);
			foreach (Function function in image.Functions)
			{
				Insert(cmd, HitKind.Symbol, function.Addr, function.DisplayName);
				if (function.UserName != null || function.Demangled != null)
				{
					Insert(cmd, HitKind.Symbol, function.Addr, function.Name);
				}
			}
			foreach (Symbol import in image.Imports)
			{
				Insert(cmd, HitKind.Symbol, import.PltAddr, import.DisplayName);
			}
			foreach (DetectedString @string in image.Strings)
			{
				Insert(cmd, HitKind.String, @string.Addr, @string.Text);
			}
			foreach (var (addr, text2) in image.Comments)
			{
				Insert(cmd, HitKind.Comment, addr, text2);
			}
			if (includeInstructions)
			{
				foreach (Function function2 in image.Functions)
				{
					ct.ThrowIfCancellationRequested();
					if (function2.IsPlt || function2.Size == 0L)
					{
						continue;
					}
					ReadOnlyMemory<byte>? readOnlyMemory = image.ReadAt(function2.Addr, (int)Math.Min(function2.Size, 2147483647uL));
					if (!readOnlyMemory.HasValue)
					{
						continue;
					}
					foreach (Instruction item in Arm64Disassembler.Disassemble(readOnlyMemory.GetValueOrDefault().Span, function2.Addr))
					{
						Insert(cmd, HitKind.Instruction, item.Addr, item.Mnemonic + " " + item.OpStr);
					}
				}
				InstructionsIndexed = true;
			}
			sqliteTransaction.Commit();
		}
	}

	public void Add(HitKind kind, ulong addr, string text)
	{
		lock (_db)
		{
			using SqliteCommand cmd = Prepare(null);
			Insert(cmd, kind, addr, text);
		}
	}

	public List<SearchHit> Search(string query, ISet<HitKind>? kinds = null, int limit = 500)
	{
		query = query.Trim();
		List<SearchHit> list = new List<SearchHit>();
		if (query.Length == 0)
		{
			return list;
		}
		lock (_db)
		{
			using SqliteCommand sqliteCommand = _db.CreateCommand();
			string text = ((kinds != null && kinds.Count > 0) ? (" AND kind IN (" + string.Join(",", kinds.Select((HitKind k) => (int)k)) + ")") : "");
			if (query.Length >= 3)
			{
				sqliteCommand.CommandText = "SELECT kind, addr, text FROM idx WHERE text MATCH $q" + text + " ORDER BY rank LIMIT $n";
				sqliteCommand.Parameters.AddWithValue("$q", "\"" + query.Replace("\"", "\"\"") + "\"");
			}
			else
			{
				sqliteCommand.CommandText = "SELECT kind, addr, text FROM idx WHERE text LIKE $q ESCAPE '\\'" + text + " LIMIT $n";
				sqliteCommand.Parameters.AddWithValue("$q", "%" + query.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%");
			}
			sqliteCommand.Parameters.AddWithValue("$n", limit);
			using SqliteDataReader sqliteDataReader = sqliteCommand.ExecuteReader();
			while (sqliteDataReader.Read())
			{
				list.Add(new SearchHit((HitKind)Convert.ToInt32(sqliteDataReader.GetValue(0)), (ulong)Convert.ToInt64(sqliteDataReader.GetValue(1)), sqliteDataReader.GetString(2)));
			}
			return list;
		}
	}

	public void Dispose()
	{
		_db.Dispose();
	}

	private SqliteCommand Prepare(SqliteTransaction? tx)
	{
		SqliteCommand sqliteCommand = _db.CreateCommand();
		sqliteCommand.Transaction = tx;
		sqliteCommand.CommandText = "INSERT INTO idx(kind, addr, text) VALUES($k, $a, $t)";
		sqliteCommand.Parameters.Add("$k", SqliteType.Integer);
		sqliteCommand.Parameters.Add("$a", SqliteType.Integer);
		sqliteCommand.Parameters.Add("$t", SqliteType.Text);
		return sqliteCommand;
	}

	private static void Insert(SqliteCommand cmd, HitKind kind, ulong addr, string text)
	{
		if (text.Length != 0)
		{
			cmd.Parameters["$k"].Value = (int)kind;
			cmd.Parameters["$a"].Value = (long)addr;
			cmd.Parameters["$t"].Value = text;
			cmd.ExecuteNonQuery();
		}
	}
}
