using System.Collections.Generic;

namespace CppSpy.App.Services;

public sealed class NavigationHistory
{
	private const int Max = 200;

	private readonly List<Location> _items = new List<Location>();

	private int _pos = -1;

	public bool CanGoBack => _pos > 0;

	public bool CanGoForward
	{
		get
		{
			if (_pos >= 0)
			{
				return _pos < _items.Count - 1;
			}
			return false;
		}
	}

	public void Clear()
	{
		_items.Clear();
		_pos = -1;
	}

	public void Visit(Location where)
	{
		if (_pos < 0 || !(_items[_pos] == where))
		{
			if (_pos < _items.Count - 1)
			{
				_items.RemoveRange(_pos + 1, _items.Count - _pos - 1);
			}
			_items.Add(where);
			if (_items.Count > 200)
			{
				_items.RemoveAt(0);
			}
			_pos = _items.Count - 1;
		}
	}

	public Location? Back()
	{
		if (!CanGoBack)
		{
			return null;
		}
		return _items[--_pos];
	}

	public Location? Forward()
	{
		if (!CanGoForward)
		{
			return null;
		}
		return _items[++_pos];
	}
}
