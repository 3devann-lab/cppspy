using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CppSpy.Core.Analysis;
using Microsoft.Data.Sqlite;

namespace CppSpy.Core;

public sealed class Project : IDisposable
{
	public const string DefaultBookmarkColor = "#FFD700";

	private SqliteConnection _db;

	private const string Schema = "CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT);\r\nCREATE TABLE IF NOT EXISTS annotations (addr INTEGER PRIMARY KEY, comment TEXT, tag TEXT);\r\nCREATE TABLE IF NOT EXISTS renames (original_name TEXT PRIMARY KEY, user_name TEXT NOT NULL);\r\nCREATE TABLE IF NOT EXISTS bookmarks (addr INTEGER PRIMARY KEY, label TEXT, color TEXT DEFAULT '#FFD700');\r\nCREATE TABLE IF NOT EXISTS patches (offset INTEGER PRIMARY KEY, original BLOB NOT NULL, replacement BLOB NOT NULL);";

	public string? FilePath { get; private set; }

	public string BinaryPath => GetMeta("binary_path") ?? "";

	public string BinarySha256 => GetMeta("binary_sha256") ?? "";

	public string Arch => GetMeta("arch") ?? "";

	public string CreatedAt => GetMeta("created_at") ?? "";

	public event Action? Changed;

	private Project(SqliteConnection db, string? path)
	{
		_db = db;
		FilePath = path;
	}

	public static Result<Project> Create(BinaryImage image, string? path = null)
	{
		try
		{
			if (path != null && File.Exists(path))
			{
				File.Delete(path);
			}
			SqliteConnection db = Connect(path);
			Exec(db, "CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT);\r\nCREATE TABLE IF NOT EXISTS annotations (addr INTEGER PRIMARY KEY, comment TEXT, tag TEXT);\r\nCREATE TABLE IF NOT EXISTS renames (original_name TEXT PRIMARY KEY, user_name TEXT NOT NULL);\r\nCREATE TABLE IF NOT EXISTS bookmarks (addr INTEGER PRIMARY KEY, label TEXT, color TEXT DEFAULT '#FFD700');\r\nCREATE TABLE IF NOT EXISTS patches (offset INTEGER PRIMARY KEY, original BLOB NOT NULL, replacement BLOB NOT NULL);");
			Project project = new Project(db, path);
			project.SetMeta("binary_path", image.Path);
			project.SetMeta("binary_sha256", image.Sha256);
			project.SetMeta("arch", image.Arch);
			project.SetMeta("created_at", DateTime.UtcNow.ToString("o"));
			return Result<Project>.Ok(project);
		}
		catch (Exception ex) when (((ex is SqliteException || ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
			return Result<Project>.Fail("Cannot create project: " + ex.Message);
		}
	}

	public static Result<Project> Open(string path)
	{
		if (!File.Exists(path))
		{
			return Result<Project>.Fail("Project file not found: " + path);
		}
		try
		{
			SqliteConnection sqliteConnection = Connect(path);
			Exec(sqliteConnection, "CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT);\r\nCREATE TABLE IF NOT EXISTS annotations (addr INTEGER PRIMARY KEY, comment TEXT, tag TEXT);\r\nCREATE TABLE IF NOT EXISTS renames (original_name TEXT PRIMARY KEY, user_name TEXT NOT NULL);\r\nCREATE TABLE IF NOT EXISTS bookmarks (addr INTEGER PRIMARY KEY, label TEXT, color TEXT DEFAULT '#FFD700');\r\nCREATE TABLE IF NOT EXISTS patches (offset INTEGER PRIMARY KEY, original BLOB NOT NULL, replacement BLOB NOT NULL);");
			Project project = new Project(sqliteConnection, path);
			if (project.GetMeta("binary_path") == null)
			{
				sqliteConnection.Dispose();
				return Result<Project>.Fail("Not a CPPSpy project (missing metadata).");
			}
			return Result<Project>.Ok(project);
		}
		catch (SqliteException ex)
		{
			return Result<Project>.Fail("Cannot open project: " + ex.Message);
		}
	}

	public Result<bool> SaveAs(string path)
	{
		try
		{
			string fullPath = Path.GetFullPath(path);
			if (FilePath != null && string.Equals(Path.GetFullPath(FilePath), fullPath, StringComparison.OrdinalIgnoreCase))
			{
				return Result<bool>.Ok(value: true);
			}
			if (File.Exists(fullPath))
			{
				File.Delete(fullPath);
			}
			using (SqliteConnection destination = Connect(fullPath))
			{
				_db.BackupDatabase(destination);
			}
			SqliteConnection.ClearAllPools();
			_db.Dispose();
			_db = Connect(fullPath);
			FilePath = fullPath;
			return Result<bool>.Ok(value: true);
		}
		catch (Exception ex) when (((ex is SqliteException || ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
			return Result<bool>.Fail("Cannot save project: " + ex.Message);
		}
	}

	public void Dispose()
	{
		_db.Dispose();
		SqliteConnection.ClearAllPools();
	}

	public bool Matches(BinaryImage image)
	{
		return string.Equals(BinarySha256, image.Sha256, StringComparison.OrdinalIgnoreCase);
	}

	public void ApplyTo(BinaryImage image)
	{
		image.Comments.Clear();
		foreach (var (key, value) in Comments())
		{
			image.Comments[key] = value;
		}
		Dictionary<string, string> dictionary = Renames();
		foreach (Function function in image.Functions)
		{
			if (dictionary.TryGetValue(function.Name, out var value2))
			{
				function.UserName = value2;
			}
		}
		foreach (Patch item in Patches())
		{
			Patcher.ApplyRaw(image, item.Offset, item.Replacement, record: true);
		}
	}

	public void SetComment(ulong addr, string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			Run("DELETE FROM annotations WHERE addr = $a", ("$a", (long)addr));
		}
		else
		{
			Run("INSERT INTO annotations(addr, comment, tag) VALUES($a, $c, NULL) ON CONFLICT(addr) DO UPDATE SET comment = excluded.comment", ("$a", (long)addr), ("$c", text));
		}
	}

	public Dictionary<ulong, string> Comments()
	{
		Dictionary<ulong, string> dictionary = new Dictionary<ulong, string>();
		foreach (object[] item in Query("SELECT addr, comment FROM annotations WHERE comment IS NOT NULL"))
		{
			dictionary[(ulong)(long)item[0]] = (string)item[1];
		}
		return dictionary;
	}

	public void SetRename(string original, string? userName)
	{
		if (string.IsNullOrWhiteSpace(userName) || userName == original)
		{
			Run("DELETE FROM renames WHERE original_name = $o", ("$o", original));
		}
		else
		{
			Run("INSERT INTO renames(original_name, user_name) VALUES($o, $u) ON CONFLICT(original_name) DO UPDATE SET user_name = excluded.user_name", ("$o", original), ("$u", userName.Trim()));
		}
	}

	public Dictionary<string, string> Renames()
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		foreach (object[] item in Query("SELECT original_name, user_name FROM renames"))
		{
			dictionary[(string)item[0]] = (string)item[1];
		}
		return dictionary;
	}

	public void SetBookmark(ulong addr, string label, string color = "#FFD700")
	{
		Run("INSERT INTO bookmarks(addr, label, color) VALUES($a, $l, $c) ON CONFLICT(addr) DO UPDATE SET label = excluded.label, color = excluded.color", ("$a", (long)addr), ("$l", label), ("$c", color));
	}

	public void RemoveBookmark(ulong addr)
	{
		Run("DELETE FROM bookmarks WHERE addr = $a", ("$a", (long)addr));
	}

	public List<Bookmark> Bookmarks()
	{
		return (from r in Query("SELECT addr, label, color FROM bookmarks ORDER BY addr")
			select new Bookmark((ulong)(long)r[0], ((string)r[1]) ?? "", ((string)r[2]) ?? "#FFD700")).ToList();
	}

	public void SetPatch(Patch patch)
	{
		Run("INSERT INTO patches(offset, original, replacement) VALUES($o, $orig, $new) ON CONFLICT(offset) DO UPDATE SET replacement = excluded.replacement", ("$o", patch.Offset), ("$orig", patch.Original), ("$new", patch.Replacement));
	}

	public void RemovePatch(long offset)
	{
		Run("DELETE FROM patches WHERE offset = $o", ("$o", offset));
	}

	public List<Patch> Patches()
	{
		return (from r in Query("SELECT offset, original, replacement FROM patches ORDER BY offset")
			select new Patch((long)r[0], (byte[])r[1], (byte[])r[2])).ToList();
	}

	private static SqliteConnection Connect(string? path)
	{
		SqliteConnection sqliteConnection = new SqliteConnection(new SqliteConnectionStringBuilder
		{
			DataSource = (path ?? ":memory:"),
			Pooling = false
		}.ToString());
		sqliteConnection.Open();
		return sqliteConnection;
	}

	private static void Exec(SqliteConnection db, string sql)
	{
		using SqliteCommand sqliteCommand = db.CreateCommand();
		sqliteCommand.CommandText = sql;
		sqliteCommand.ExecuteNonQuery();
	}

	private void Run(string sql, params (string Name, object Value)[] args)
	{
		using SqliteCommand sqliteCommand = _db.CreateCommand();
		sqliteCommand.CommandText = sql;
		for (int i = 0; i < args.Length; i++)
		{
			var (parameterName, value) = args[i];
			sqliteCommand.Parameters.AddWithValue(parameterName, value);
		}
		sqliteCommand.ExecuteNonQuery();
		this.Changed?.Invoke();
	}

	private List<object?[]> Query(string sql, params (string Name, object Value)[] args)
	{
		using SqliteCommand sqliteCommand = _db.CreateCommand();
		sqliteCommand.CommandText = sql;
		for (int i = 0; i < args.Length; i++)
		{
			var (parameterName, value) = args[i];
			sqliteCommand.Parameters.AddWithValue(parameterName, value);
		}
		using SqliteDataReader sqliteDataReader = sqliteCommand.ExecuteReader();
		List<object[]> list = new List<object[]>();
		while (sqliteDataReader.Read())
		{
			object[] array = new object[sqliteDataReader.FieldCount];
			for (int j = 0; j < array.Length; j++)
			{
				array[j] = (sqliteDataReader.IsDBNull(j) ? null : sqliteDataReader.GetValue(j));
			}
			list.Add(array);
		}
		return list;
	}

	public string? GetMeta(string key)
	{
		object?[]? array = Query("SELECT value FROM meta WHERE key = $k", ("$k", key)).FirstOrDefault();
		return ((array != null) ? array[0] : null) as string;
	}

	public void SetMeta(string key, string value)
	{
		Run("INSERT INTO meta(key, value) VALUES($k, $v) ON CONFLICT(key) DO UPDATE SET value = excluded.value", ("$k", key), ("$v", value));
	}
}
