using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CppSpy.App.Controls;
using CppSpy.App.Dialogs;
using CppSpy.App.Documents;
using CppSpy.App.Services;
using CppSpy.App.ViewModels;
using CppSpy.App.Views;
using CppSpy.Core;
using CppSpy.Core.Analysis;
using CppSpy.Core.Arch;
using CppSpy.Core.Decompiler;
using CppSpy.Core.Explorer;
using CppSpy.Core.Il2Cpp;
using CppSpy.Core.Licensing;
using Microsoft.Win32;

namespace CppSpy.App;

public partial class MainWindow : Window
{
	private sealed class TabEntry
	{
		public required TabItem Tab { get; init; }

		public required TextBlock Title { get; init; }

		public required string Key { get; set; }

		public required UIElement Content { get; set; }

		public bool Preview { get; set; }
	}

	private readonly Dictionary<string, TabEntry> _tabs = new Dictionary<string, TabEntry>();

	private TabEntry? _previewTab;

	private readonly NavigationHistory _history = new NavigationHistory();

	private bool _navigatingHistory;

	private SearchDialog? _search;

	private readonly AppSettings _settings = AppSettings.Load();

	private Workspace? _ws;

	private int _loadGeneration;

	private GridLength _xrefWidth = new GridLength(340.0);

	private bool _devShotDone;

	private bool _bannerDismissed;

	private IEnumerable<FunctionDocument> FunctionDocuments => _tabs.Values.Select((TabEntry t) => t.Content).OfType<FunctionDocument>();

	private IEnumerable<IDocumentView> Documents => _tabs.Values.Select((TabEntry t) => t.Content).OfType<IDocumentView>();

	private bool HasImage => _ws != null;

	private WorkspacePrompts Prompts => new WorkspacePrompts(delegate(string message)
	{
		if (MessageBox.Show(this, message, "Binary not found", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
		{
			return (string?)null;
		}
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = "Locate the file",
			Filter = "Libraries and packages (*.so;*.apk;*.aab)|*.so;*.apk;*.aab|All files (*.*)|*.*"
		};
		return (openFileDialog.ShowDialog(this) != true) ? null : openFileDialog.FileName;
	}, (string message) => MessageBox.Show(this, message, "Project mismatch", MessageBoxButton.YesNo, MessageBoxImage.Exclamation) == MessageBoxResult.Yes, (IReadOnlyList<string> entries) => ChooseFromList("Choose a library", "This package contains several native libraries. Pick the one to analyse:", entries));

	private async Task DevScreenshotIfRequestedAsync()
	{
		string shot = Environment.GetEnvironmentVariable("CPPSPY_SHOT");
		if (shot == null || shot.Length <= 0)
		{
			return;
		}
		int i = 0;
		while (_ws != null && i < 200 && !_ws.SearchReady)
		{
			await Task.Delay(100);
			i++;
		}
		Workspace ws = _ws;
		if (ws != null)
		{
			string text = Environment.GetEnvironmentVariable("CPPSPY_VIEW") ?? "";
			string[] array = text.Split('|', StringSplitOptions.RemoveEmptyEntries);
			foreach (string text2 in array)
			{
				int num = text2.IndexOf(':');
				string obj = ((num < 0) ? text2 : text2.Substring(0, num));
				string arg = ((num < 0) ? "" : text2.Substring(num + 1));
				Il2CppProgram p = ws.Il2Cpp;
				switch (obj)
				{
				case "fn":
				{
					Function function = FindFunction(arg);
					if (function != null)
					{
						OpenFunction(function, 0uL);
					}
					break;
				}
				case "method":
					if (p != null)
					{
						CppSpy.Core.Il2Cpp.MethodInfo methodInfo = p.Methods.FirstOrDefault((CppSpy.Core.Il2Cpp.MethodInfo m) => m.Name == arg || p.MethodSymbol(m) == arg || p.MethodSymbol(m).EndsWith("$$" + arg));
						if (methodInfo != null)
						{
							OpenMethod(methodInfo.Index);
						}
					}
					break;
				case "type":
					if (p != null)
					{
						int num3 = Array.FindIndex(p.Types, (CppSpy.Core.Il2Cpp.TypeInfo t) => t.RawName == arg || p.TypeName(t.Index) == arg);
						if (num3 >= 0)
						{
							OpenType(num3);
						}
					}
					break;
				case "view":
					if (CurrentTab()?.Content is TypeDocument typeDocument)
					{
						typeDocument.SetDialect(arg == "cpp");
					}
					else
					{
						CurrentFunctionDocument()?.ShowView(arg);
					}
					break;
				case "symbols":
					OpenSymbols();
					break;
				case "script":
					if (p != null)
					{
						int num2 = Array.FindIndex(p.Types, (CppSpy.Core.Il2Cpp.TypeInfo t) => t.DeclaringIndex < 0 && (t.RawName == arg || p.TypeName(t.Index) == arg));
						if (num2 >= 0)
						{
							OpenScript(num2);
							await Task.Delay(2500);
						}
					}
					break;
				case "hex":
					OpenHex(long.Parse(arg, NumberStyles.HexNumber));
					break;
				case "console":
					ToggleConsole();
					await ConsolePane.RunAsync(arg);
					break;
				case "tab":
					Sidebar.SelectTab(Enum.Parse<SidebarTab>(arg, ignoreCase: true));
					break;
				case "filter":
					Sidebar.SetFilter(arg);
					await Task.Delay(900);
					break;
				case "rename":
				{
					Function function2 = FindFunction(arg.Split('=')[0]);
					if (function2 == null)
					{
						break;
					}
					ws.RenameFunction(function2, arg.Split('=')[1]);
					foreach (FunctionDocument functionDocument in FunctionDocuments)
					{
						functionDocument.RefreshHeader();
						functionDocument.RefreshContent();
					}
					break;
				}
				case "comment":
				{
					string[] array4 = arg.Split('=', 2);
					ws.SetComment(Convert.ToUInt64(array4[0], 16), array4[1]);
					foreach (FunctionDocument functionDocument2 in FunctionDocuments)
					{
						functionDocument2.RefreshAnnotations();
					}
					break;
				}
				case "patch":
				{
					string[] array3 = arg.Split('=', 2);
					ulong addr2 = Convert.ToUInt64(array3[0], 16);
					ApplyPatch(addr2, Arm64Assembler.Assemble(array3[1], addr2).Unwrap());
					break;
				}
				case "search":
					ShowSearch();
					_search.FocusQuery(arg);
					await Task.Delay(1200);
					RenderToPng(_search, shot.Replace(".png", ".search.png"));
					_search.Close();
					break;
				case "patchdlg":
				{
					string[] array2 = arg.Split('=', 2);
					ulong addr = Convert.ToUInt64(array2[0], 16);
					PatchDialog dlg = PatchDialog.Create(this, ws.Image, addr, array2[1]);
					dlg.Show();
					await Task.Delay(800);
					RenderToPng(dlg, shot.Replace(".png", ".patch.png"));
					dlg.Close();
					break;
				}
				case "palette":
				{
					IReadOnlyList<ExplorerNode> hits = ExplorerBuilder.SearchFunctions(ws.Image, arg, 30);
					PaletteWindow pal = new PaletteWindow(this, "Go to...", (string _) => hits.Select((ExplorerNode n) => new PaletteItem(n.Title, n.Detail, NodeStyle.For(n.Kind), n)).ToList(), delegate
					{
					}, showAllWhenEmpty: true);
					pal.Show();
					await Task.Delay(600);
					RenderToPng(pal, shot.Replace(".png", ".palette.png"));
					pal.Close();
					break;
				}
				case "theme":
					if (arg == "dark")
					{
						OnTheme(ThemeDark, new RoutedEventArgs());
						await Task.Delay(500);
					}
					else if (arg == "light")
					{
						OnTheme(ThemeLight, new RoutedEventArgs());
						await Task.Delay(500);
					}
					break;
				case "wait":
					await Task.Delay(int.Parse(arg));
					break;
				}
				await Task.Delay(500);
			}
		}
		await Task.Delay(700);
		UpdateLayout();
		RenderToPng(this, shot);
		_devShotDone = true;
		Application.Current.Shutdown();
	}

	private Function? FindFunction(string name)
	{
		return _ws?.Image.Functions.FirstOrDefault((Function f) => f.Name == name || f.DisplayName == name || f.Name.EndsWith("$$" + name) || f.DisplayName.EndsWith("." + name));
	}

	private static void RenderToPng(Window window, string path)
	{
		window.UpdateLayout();
		FrameworkElement frameworkElement = (FrameworkElement)window.Content;
		DpiScale dpi = VisualTreeHelper.GetDpi(window);
		int pixelWidth = (int)(frameworkElement.ActualWidth * dpi.DpiScaleX);
		int pixelHeight = (int)(frameworkElement.ActualHeight * dpi.DpiScaleY);
		RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, 96.0 * dpi.DpiScaleX, 96.0 * dpi.DpiScaleY, PixelFormats.Pbgra32);
		Color color = (ThemeBus.IsDark ? Color.FromRgb(32, 32, 32) : Color.FromRgb(243, 243, 243));
		DrawingVisual drawingVisual = new DrawingVisual();
		using (DrawingContext drawingContext = drawingVisual.RenderOpen())
		{
			drawingContext.DrawRectangle(new SolidColorBrush(color), null, new Rect(0.0, 0.0, frameworkElement.ActualWidth, frameworkElement.ActualHeight));
		}
		renderTargetBitmap.Render(drawingVisual);
		renderTargetBitmap.Render(frameworkElement);
		PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
		pngBitmapEncoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap));
		using FileStream stream = File.Create(path);
		pngBitmapEncoder.Save(stream);
	}

	private TabEntry OpenDoc(string key, Func<(UIElement Content, string Title)> create, bool preview)
	{
		if (_tabs.TryGetValue(key, out TabEntry value))
		{
			Tabs.SelectedItem = value.Tab;
			if (!preview)
			{
				Promote(value);
			}
			return value;
		}
		var (content, text) = create();
		if (preview)
		{
			TabEntry previewTab = _previewTab;
			if (previewTab != null)
			{
				_tabs.Remove(previewTab.Key);
				previewTab.Key = key;
				previewTab.Content = content;
				previewTab.Tab.Content = content;
				previewTab.Title.Text = text;
				_tabs[key] = previewTab;
				Tabs.SelectedItem = previewTab.Tab;
				return previewTab;
			}
		}
		TabEntry tabEntry = MakeTab(key, text, content, preview);
		_tabs[key] = tabEntry;
		Tabs.Items.Add(tabEntry.Tab);
		Tabs.SelectedItem = tabEntry.Tab;
		if (preview)
		{
			_previewTab = tabEntry;
		}
		UpdateWelcome();
		return tabEntry;
	}

	private TabEntry MakeTab(string key, string title, UIElement content, bool preview)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = title,
			VerticalAlignment = VerticalAlignment.Center,
			MaxWidth = 260.0,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		Button button = new Button
		{
			Content = "\ue711",
			FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			Padding = new Thickness(5.0, 3.0, 5.0, 3.0),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			BorderThickness = new Thickness(0.0),
			Background = Brushes.Transparent,
			FontSize = 9.0,
			ToolTip = "Close (Ctrl+W)"
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			ToolTip = key
		};
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(button);
		TabItem tab = new TabItem
		{
			Header = stackPanel,
			Content = content
		};
		TabEntry entry = new TabEntry
		{
			Tab = tab,
			Title = textBlock,
			Key = key,
			Content = content,
			Preview = preview
		};
		if (preview)
		{
			textBlock.FontStyle = FontStyles.Italic;
		}
		button.Click += delegate
		{
			CloseTab(entry);
		};
		stackPanel.MouseDown += delegate(object _, MouseButtonEventArgs e)
		{
			if (e.ChangedButton == MouseButton.Middle)
			{
				CloseTab(entry);
			}
		};
		stackPanel.MouseLeftButtonDown += delegate(object _, MouseButtonEventArgs e)
		{
			if (e.ClickCount == 2)
			{
				Promote(entry);
			}
		};
		ContextMenu menu = new ContextMenu();
		Item("Close", delegate
		{
			CloseTab(entry);
		});
		Item("Close others", delegate
		{
			foreach (TabEntry item in _tabs.Values.Where((TabEntry t) => t != entry).ToList())
			{
				CloseTab(item);
			}
		});
		Item("Close all", CloseAllTabs);
		menu.Items.Add(new Separator());
		Item("Keep open", delegate
		{
			Promote(entry);
		});
		stackPanel.ContextMenu = menu;
		return entry;
		void Item(string text, Action act)
		{
			MenuItem menuItem = new MenuItem
			{
				Header = text
			};
			menuItem.Click += delegate
			{
				act();
			};
			menu.Items.Add(menuItem);
		}
	}

	private void Promote(TabEntry e)
	{
		if (e.Preview)
		{
			e.Preview = false;
			e.Title.FontStyle = FontStyles.Normal;
			if (_previewTab == e)
			{
				_previewTab = null;
			}
		}
	}

	private void CloseTab(TabEntry e)
	{
		Tabs.Items.Remove(e.Tab);
		_tabs.Remove(e.Key);
		if (_previewTab == e)
		{
			_previewTab = null;
		}
		UpdateWelcome();
	}

	private void CloseCurrentTab()
	{
		TabEntry tabEntry = CurrentTab();
		if (tabEntry != null)
		{
			CloseTab(tabEntry);
		}
	}

	private void CloseAllTabs()
	{
		Tabs.Items.Clear();
		_tabs.Clear();
		_previewTab = null;
		UpdateWelcome();
	}

	private TabEntry? CurrentTab()
	{
		object selectedItem = Tabs.SelectedItem;
		TabItem ti = selectedItem as TabItem;
		if (ti == null)
		{
			return null;
		}
		return _tabs.Values.FirstOrDefault((TabEntry t) => t.Tab == ti);
	}

	private void UpdateWelcome()
	{
		Welcome.Visibility = ((Tabs.Items.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (e.OriginalSource != Tabs)
		{
			return;
		}
		UpdateWelcome();
		if (CurrentTab()?.Content is FunctionDocument functionDocument)
		{
			InstructionRow selectedRow = functionDocument.SelectedRow;
			if (selectedRow != null)
			{
				OnInstructionSelected(functionDocument, selectedRow.Addr);
				return;
			}
		}
		if (CurrentTab()?.Content is FunctionDocument functionDocument2)
		{
			UpdateXRefs(functionDocument2.Function, functionDocument2.Function.Addr, preferInstruction: false);
			return;
		}
		UIElement uIElement = CurrentTab()?.Content;
		if ((uIElement is TypeDocument || uIElement is ScriptDocument) ? true : false)
		{
			XRefs.Clear();
		}
	}

	private FunctionDocument? CurrentFunctionDocument()
	{
		return CurrentTab()?.Content as FunctionDocument;
	}

	private Function? CurrentFunction()
	{
		return CurrentFunctionDocument()?.Function;
	}

	private void OpenFunction(Function fn, ulong focusAddr = 0uL, bool preview = false)
	{
		if (_ws == null)
		{
			return;
		}
		TabEntry tabEntry = OpenDoc($"fn:{fn.Addr:X}", delegate
		{
			FunctionDocument doc = new FunctionDocument(_ws, fn);
			doc.AddressSelected += delegate(ulong a)
			{
				OnInstructionSelected(doc, a);
			};
			doc.Navigate += delegate(ulong a)
			{
				NavigateTo(a);
			};
			doc.ActionRequested += delegate(DisasmAction act, InstructionRow? row)
			{
				HandleAction(doc, act, row);
			};
			doc.RefActivated += HandleRef;
			return ((UIElement Content, string Title))(Content: doc, Title: doc.Title);
		}, preview);
		Visit(new Location("fn", (long)fn.Addr, (long)focusAddr, 0L));
		if (tabEntry.Content is FunctionDocument functionDocument)
		{
			if (focusAddr != 0L && focusAddr != fn.Addr)
			{
				functionDocument.SelectAddress(focusAddr);
			}
			UpdateXRefs(fn, (focusAddr != 0L) ? focusAddr : fn.Addr, preferInstruction: false);
		}
	}

	private void OpenType(int typeDef, int method = -1, int field = -1, bool preview = false)
	{
		if (_ws?.Il2Cpp == null || typeDef < 0 || typeDef >= _ws.Il2Cpp.Types.Length)
		{
			return;
		}
		if (OpenDoc($"type:{typeDef}", delegate
		{
			TypeDocument typeDocument2 = new TypeDocument(_ws, typeDef);
			typeDocument2.RefActivated += HandleRef;
			return ((UIElement Content, string Title))(Content: typeDocument2, Title: typeDocument2.Title);
		}, preview).Content is TypeDocument typeDocument)
		{
			if (method >= 0)
			{
				typeDocument.ScrollToMethod(method);
			}
			else if (field >= 0)
			{
				typeDocument.ScrollToField(field);
			}
		}
		Visit(new Location("type", typeDef, method + 1, field + 1));
		XRefs.Clear();
	}

	private void OpenScript(int typeDef, int method = -1, bool preview = false)
	{
		if (_ws?.Il2Cpp != null && typeDef >= 0 && typeDef < _ws.Il2Cpp.Types.Length)
		{
			if (OpenDoc($"script:{typeDef}", delegate
			{
				ScriptDocument scriptDocument2 = new ScriptDocument(_ws, typeDef);
				scriptDocument2.RefActivated += HandleRef;
				return ((UIElement Content, string Title))(Content: scriptDocument2, Title: scriptDocument2.Title);
			}, preview).Content is ScriptDocument scriptDocument && method >= 0)
			{
				scriptDocument.ScrollToMethod(method);
			}
			Visit(new Location("script", typeDef, method + 1, 0L));
			XRefs.Clear();
		}
	}

	private void OpenMethod(int methodIndex, bool preview = false)
	{
		Il2CppProgram il2CppProgram = _ws?.Il2Cpp;
		if (il2CppProgram == null || methodIndex < 0 || methodIndex >= il2CppProgram.Methods.Length)
		{
			return;
		}
		CppSpy.Core.Il2Cpp.MethodInfo methodInfo = il2CppProgram.Methods[methodIndex];
		if (methodInfo.Address != 0L)
		{
			Function function = _ws.Image.FunctionAt(methodInfo.Address);
			if (function != null)
			{
				OpenFunction(function, 0uL, preview);
				return;
			}
		}
		OpenType(methodInfo.TypeIndex, methodIndex, -1, preview);
	}

	private void OpenHex(long offset, bool preview = false)
	{
		if (_ws == null)
		{
			return;
		}
		TabEntry tabEntry = OpenDoc("hex", delegate
		{
			HexView hexView = new HexView(_ws.Image);
			hexView.OffsetSelected += delegate(long o)
			{
				TextBlock statusAddr = StatusAddr;
				ulong? num = _ws?.Image.OffsetToVaddr((ulong)o);
				object text;
				if (num.HasValue)
				{
					ulong valueOrDefault = num.GetValueOrDefault();
					text = $"0x{valueOrDefault:X}";
				}
				else
				{
					text = $"file +0x{o:X}";
				}
				statusAddr.Text = (string)text;
			};
			hexView.PatchRequested += HexPatchRequested;
			return ((UIElement Content, string Title))(Content: hexView, Title: "Hex");
		}, preview);
		HexView hex = (HexView)tabEntry.Content;
		hex.Dispatcher.BeginInvoke((Action)delegate
		{
			hex.GoToOffset(offset);
		}, DispatcherPriority.Loaded);
		Visit(new Location("hex", offset, 0L, 0L));
	}

	private void OpenSymbols()
	{
		if (_ws == null)
		{
			return;
		}
		OpenDoc("symbols", delegate
		{
			SymbolsView symbolsView = new SymbolsView(_ws.Image);
			symbolsView.Navigate += delegate(ulong a)
			{
				NavigateTo(a);
			};
			return ((UIElement Content, string Title))(Content: symbolsView, Title: "Imports/Exports");
		}, preview: false);
	}

	private void NavigateTo(ulong addr)
	{
		if (_ws == null)
		{
			return;
		}
		BinaryImage image = _ws.Image;
		Function function = image.FunctionAt(addr);
		if (function != null)
		{
			OpenFunction(function, (addr == function.Addr) ? 0 : addr);
			return;
		}
		ulong? num = image.VaddrToOffset(addr);
		if (num.HasValue)
		{
			ulong valueOrDefault = num.GetValueOrDefault();
			OpenHex((long)valueOrDefault);
			return;
		}
		StatusState.Text = $"0x{addr:X} is not mapped in the file";
	}

	private void ActivateNode(ExplorerNode node, bool preview)
	{
		if (_ws == null)
		{
			return;
		}
		Il2CppProgram il2Cpp = _ws.Il2Cpp;
		object tag = node.Tag;
		if (!(tag is Function fn))
		{
			if (!(tag is TypeTag typeTag))
			{
				if (!(tag is ScriptTag scriptTag))
				{
					if (!(tag is MethodTag methodTag))
					{
						if (!(tag is FieldTag fieldTag))
						{
							if (!(tag is PropertyTag propertyTag))
							{
								if (!(tag is EventTag eventTag))
								{
									if (!(tag is LiteralTag literalTag))
									{
										if (!(tag is DetectedString detectedString))
										{
											if (tag is Section section)
											{
												if (section.HasFileData)
												{
													OpenHex((long)section.Offset, preview);
												}
											}
											else if (!(tag is Segment segment))
											{
												if (!(tag is Bookmark bookmark))
												{
													if (!(tag is JniEntry jniEntry))
													{
														if (!(tag is Patch patch))
														{
															if (!(tag is Symbol symbol))
															{
																return;
															}
															if (symbol.PltAddr == 0L)
															{
																if (symbol.Addr != 0L)
																{
																	Symbol symbol2 = symbol;
																	NavigateTo(symbol2.Addr);
																	return;
																}
																TextBlock statusState = StatusState;
																string name = symbol.Name;
																string library = symbol.Library;
																statusState.Text = "Import: " + name + ((library != null) ? (" (from " + library + ")") : "");
															}
															else
															{
																Symbol symbol3 = symbol;
																NavigateTo(symbol3.PltAddr);
															}
														}
														else
														{
															OpenHex(patch.Offset, preview);
														}
													}
													else
													{
														NavigateTo(jniEntry.Addr);
													}
												}
												else
												{
													NavigateTo(bookmark.Addr);
												}
											}
											else
											{
												OpenHex((long)segment.Offset, preview);
											}
										}
										else
										{
											OpenHex((long)detectedString.Offset, preview);
										}
									}
									else if (il2Cpp != null)
									{
										StatusState.Text = $"String literal #{literalTag.Index}: \"{ExplorerBuilder.Preview(il2Cpp.Meta.GetStringLiteral(literalTag.Index), 200)}\"";
									}
								}
								else
								{
									OpenType(eventTag.TypeDef, eventTag.Method, -1, preview);
								}
							}
							else
							{
								OpenType(propertyTag.TypeDef, propertyTag.Method, -1, preview);
							}
						}
						else if (il2Cpp != null)
						{
							OpenType(il2Cpp.Index.FieldOwner(fieldTag.Field), -1, fieldTag.Field, preview);
						}
					}
					else
					{
						OpenMethod(methodTag.Method, preview);
					}
				}
				else
				{
					OpenScript(scriptTag.TypeDef, -1, preview);
				}
			}
			else
			{
				OpenType(typeTag.TypeDef, -1, -1, preview);
			}
		}
		else
		{
			OpenFunction(fn, 0uL, preview);
		}
	}

	private void HandleRef(CodeRef r)
	{
		Il2CppProgram il2CppProgram = _ws?.Il2Cpp;
		if (il2CppProgram != null)
		{
			switch (r.Kind)
			{
			case RefKind.Type:
				OpenType(r.Id);
				break;
			case RefKind.Method:
			case RefKind.GenericMethod:
				OpenMethod(r.Id);
				break;
			case RefKind.Field:
				OpenType(il2CppProgram.Index.FieldOwner(r.Id), -1, r.Id);
				break;
			case RefKind.Property:
			case RefKind.Event:
				break;
			}
		}
	}

	private void Visit(Location where)
	{
		if (!_navigatingHistory)
		{
			_history.Visit(where);
		}
	}

	private void GoBack()
	{
		Location? location = _history.Back();
		if (location.HasValue)
		{
			Location valueOrDefault = location.GetValueOrDefault();
			Replay(valueOrDefault);
		}
	}

	private void GoForward()
	{
		Location? location = _history.Forward();
		if (location.HasValue)
		{
			Location valueOrDefault = location.GetValueOrDefault();
			Replay(valueOrDefault);
		}
	}

	private void Replay(Location l)
	{
		if (_ws == null)
		{
			return;
		}
		_navigatingHistory = true;
		try
		{
			switch (l.Kind)
			{
			case "fn":
			{
				Function function = _ws.Image.FunctionAt((ulong)l.A);
				if (function != null)
				{
					OpenFunction(function, (ulong)l.B);
				}
				break;
			}
			case "type":
				OpenType((int)l.A, (int)l.B - 1, (int)l.C - 1);
				break;
			case "script":
				OpenScript((int)l.A, (int)l.B - 1);
				break;
			case "hex":
				OpenHex(l.A);
				break;
			}
		}
		finally
		{
			_navigatingHistory = false;
		}
	}

	private void OnInstructionSelected(FunctionDocument doc, ulong addr)
	{
		if (_ws == null || CurrentTab()?.Content != doc)
		{
			return;
		}
		StatusAddr.Text = $"0x{addr:X}";
		UpdateXRefs(doc.Function, addr, preferInstruction: true);
		if (_tabs.TryGetValue("hex", out TabEntry value))
		{
			ulong? num = _ws.Image.VaddrToOffset(addr);
			if (num.HasValue)
			{
				ulong valueOrDefault = num.GetValueOrDefault();
				((HexView)value.Content).GoToOffset((long)valueOrDefault);
			}
		}
	}

	private void UpdateXRefs(Function fn, ulong addr, bool preferInstruction)
	{
		if (_ws == null)
		{
			return;
		}
		BinaryImage image = _ws.Image;
		IReadOnlyList<XRef> readOnlyList = image.XRefs.To(addr);
		IReadOnlyList<XRef> readOnlyList2 = image.XRefs.From(addr);
		if (preferInstruction && (readOnlyList.Count > 0 || readOnlyList2.Count > 0))
		{
			XRefs.Show(image, $"0x{addr:X} in {fn.DisplayName}", readOnlyList, readOnlyList2);
		}
		else
		{
			XRefs.Show(image, fn.DisplayName, image.XRefs.To(fn.Addr), from x in image.XRefs.FromRange(fn.Addr, fn.End)
				where x.Kind != XRefKind.Jump || !fn.Contains(x.Dst)
				select x);
		}
	}

	private void Jump()
	{
		if (_ws != null)
		{
			string text = InputDialog.Ask(this, "Jump to address", "Address (hex) or name:", "", "Examples: 0x11008   11008   Java_com_example_Foo_hello   sub_00011034+0x10   Game.Player.Heal", (string t) => AddressResolver.Resolve(_ws.Image, t).Error);
			if (text != null)
			{
				NavigateTo(AddressResolver.Resolve(_ws.Image, text).Unwrap());
			}
		}
	}

	private void GoToAnything()
	{
		if (_ws == null)
		{
			return;
		}
		Workspace ws = _ws;
		new PaletteWindow(this, "Go to type, method, function or string...", delegate(string query)
		{
			List<PaletteItem> list = new List<PaletteItem>();
			if (query.Length < 2)
			{
				return list;
			}
			IEnumerable<ExplorerNode> enumerable = ExplorerBuilder.SearchFunctions(ws.Image, query, 60);
			Il2CppProgram il2Cpp = ws.Il2Cpp;
			if (il2Cpp != null)
			{
				enumerable = ExplorerBuilder.SearchTypes(il2Cpp, query, 60).Concat(enumerable);
			}
			enumerable = enumerable.Concat(ExplorerBuilder.SearchStrings(ws.Image, query, 20));
			foreach (ExplorerNode item in enumerable.Take(120))
			{
				list.Add(new PaletteItem(item.Title, item.Detail, NodeStyle.For(item.Kind), item));
			}
			return list;
		}, delegate(PaletteItem item)
		{
			if (item.Tag is ExplorerNode node)
			{
				ActivateNode(node, preview: false);
			}
		}).Show();
	}

	private void ShowCommandPalette()
	{
		List<RoutedUICommand> commands = (from f in typeof(AppCommands).GetFields()
			where f.GetValue(null) is RoutedUICommand
			select (RoutedUICommand)f.GetValue(null)).Concat(new RoutedUICommand[3]
		{
			ApplicationCommands.Open,
			ApplicationCommands.Save,
			ApplicationCommands.SaveAs
		}).ToList();
		new PaletteWindow(this, "Type a command...", (string query) => (from c in commands
			where c.Text.Replace("_", "").Contains(query, StringComparison.OrdinalIgnoreCase) || query.Length == 0
			select new PaletteItem(c.Text.Replace("_", "").Replace("&&", "&"), c.InputGestures.OfType<KeyGesture>().FirstOrDefault()?.GetDisplayStringForCulture(CultureInfo.CurrentCulture), NodeStyle.For(NodeKind.Group), c)).ToList(), delegate(PaletteItem item)
		{
			if (item.Tag is RoutedUICommand routedUICommand && routedUICommand.CanExecute(null, this))
			{
				routedUICommand.Execute(null, this);
			}
		}, showAllWhenEmpty: true).Show();
	}

	private void ShowSearch()
	{
		if (_ws == null)
		{
			return;
		}
		if (_search == null || !_search.IsLoaded)
		{
			_search = new SearchDialog(this, _ws, delegate(ulong addr)
			{
				NavigateTo(addr);
			});
			_search.Closed += delegate
			{
				_search = null;
			};
			_search.Show();
		}
		_search.Activate();
		_search.FocusQuery();
	}

	private void ExportDot()
	{
		if (_ws == null)
		{
			return;
		}
		Function function = CurrentFunction();
		if (function == null || !Analyzer.Prepare(_ws.Image, function).IsOk)
		{
			return;
		}
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			Title = "Export control flow graph",
			Filter = "Graphviz DOT (*.dot)|*.dot",
			FileName = Sanitize(function.DisplayName) + ".dot"
		};
		if (saveFileDialog.ShowDialog(this) != true)
		{
			return;
		}
		try
		{
			File.WriteAllText(saveFileDialog.FileName, BasicBlockBuilder.ToDot(function));
			StatusState.Text = "Exported " + Path.GetFileName(saveFileDialog.FileName);
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
			MessageBox.Show(this, ex.Message, "Cannot write file", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private static string Sanitize(string name)
	{
		char[] bad = Path.GetInvalidFileNameChars();
		string text = new string(name.Select((char c) => (!((ReadOnlySpan<char>)bad).Contains(c)) ? c : '_').ToArray());
		if (text.Length <= 80)
		{
			return text;
		}
		return text.Substring(0, 80);
	}

	private void HandleAction(FunctionDocument doc, DisasmAction action, InstructionRow? row)
	{
		if (_ws == null)
		{
			return;
		}
		Function function = doc.Function;
		switch (action)
		{
		case DisasmAction.Comment:
		{
			if (row == null)
			{
				break;
			}
			string valueOrDefault = _ws.Image.Comments.GetValueOrDefault(row.Addr, "");
			string text = InputDialog.Ask(this, "Comment", $"Comment for 0x{row.Addr:X}  ({row.AsmText})", valueOrDefault, "Leave empty to remove the comment.");
			if (text == null)
			{
				break;
			}
			_ws.SetComment(row.Addr, text);
			{
				foreach (FunctionDocument functionDocument in FunctionDocuments)
				{
					functionDocument.RefreshAnnotations();
				}
				break;
			}
		}
		case DisasmAction.Rename:
			RenameFunction(function);
			break;
		case DisasmAction.Bookmark:
		{
			if (row == null)
			{
				break;
			}
			string label = function.DisplayName + ((row.Addr == function.Addr) ? "" : $"+0x{row.Addr - function.Addr:X}");
			bool flag = _ws.ToggleBookmark(row.Addr, label);
			foreach (FunctionDocument functionDocument2 in FunctionDocuments)
			{
				functionDocument2.RefreshAnnotations();
			}
			Sidebar.RefreshBinary();
			StatusState.Text = (flag ? $"Bookmarked 0x{row.Addr:X}" : $"Removed bookmark at 0x{row.Addr:X}");
			break;
		}
		case DisasmAction.XRefs:
			if (row != null)
			{
				UpdateXRefs(function, row.Addr, preferInstruction: true);
				if (!XRefMenu.IsChecked)
				{
					XRefMenu.IsChecked = true;
					ApplyXRefVisibility();
				}
			}
			break;
		case DisasmAction.Cfg:
			doc.ShowView("graph");
			break;
		case DisasmAction.Patch:
			if (row != null && RequirePro("Patching"))
			{
				byte[] array = PatchDialog.Ask(this, _ws.Image, row.Addr, row.AsmText);
				if (array != null)
				{
					ApplyPatch(row.Addr, array);
				}
			}
			break;
		case DisasmAction.Nop:
			if (row != null && RequirePro("Patching"))
			{
				ApplyPatch(row.Addr, new byte[4] { 31, 32, 3, 213 });
			}
			break;
		}
	}

	private void RenameFunction(Function fn)
	{
		if (_ws == null)
		{
			return;
		}
		string text = InputDialog.Ask(this, "Rename function", "New name for " + fn.Name, fn.UserName ?? fn.DisplayName, "Leave empty to restore the original name.");
		if (text == null)
		{
			return;
		}
		_ws.RenameFunction(fn, text);
		if (_tabs.TryGetValue($"fn:{fn.Addr:X}", out TabEntry value) && value.Content is FunctionDocument functionDocument)
		{
			value.Title.Text = functionDocument.Title;
		}
		foreach (FunctionDocument functionDocument2 in FunctionDocuments)
		{
			functionDocument2.RefreshHeader();
		}
		Sidebar.RefreshActive();
		StatusState.Text = "Renamed to " + fn.DisplayName;
	}

	private void ApplyPatch(ulong addr, byte[] bytes)
	{
		if (_ws != null)
		{
			Result<Patch> result = _ws.PatchBytes(addr, bytes);
			if (!result.IsOk)
			{
				MessageBox.Show(this, result.Error, "Cannot patch", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				return;
			}
			AfterPatch($"Patched {bytes.Length} byte(s) at 0x{addr:X}");
		}
	}

	private void AfterPatch(string status)
	{
		foreach (IDocumentView document in Documents)
		{
			document.RefreshContent();
		}
		if (_tabs.TryGetValue("hex", out TabEntry value))
		{
			((HexView)value.Content).Refresh();
		}
		Sidebar.RefreshBinary();
		UpdateProjectStatus();
		StatusState.Text = status;
	}

	private void HexPatchRequested(long offset)
	{
		if (_ws == null || !RequirePro("Patching"))
		{
			return;
		}
		ulong? num = _ws.Image.OffsetToVaddr((ulong)offset);
		ulong valueOrDefault;
		object obj;
		if (num.HasValue)
		{
			valueOrDefault = num.GetValueOrDefault();
			ReadOnlyMemory<byte>? readOnlyMemory = _ws.Image.ReadAt(valueOrDefault, 4);
			if (readOnlyMemory.HasValue)
			{
				ReadOnlyMemory<byte> valueOrDefault2 = readOnlyMemory.GetValueOrDefault();
				if (valueOrDefault2.Length == 4)
				{
					obj = Convert.ToHexString(valueOrDefault2.Span);
					goto IL_008f;
				}
			}
			obj = "";
			goto IL_008f;
		}
		StatusState.Text = "That part of the file is not mapped into memory, so it cannot be patched from here.";
		return;
		IL_008f:
		string initialAsm = (string)obj;
		byte[] array = PatchDialog.Ask(this, _ws.Image, valueOrDefault, initialAsm, hexMode: true);
		if (array != null)
		{
			ApplyPatch(valueOrDefault, array);
		}
	}

	private void RevertPatches()
	{
		if (_ws != null && _ws.Image.Patches.Count != 0 && MessageBox.Show(this, $"Revert all {_ws.Image.Patches.Count} patch(es)?", "Revert patches", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
		{
			_ws.RevertAllPatches();
			AfterPatch("All patches reverted");
		}
	}

	private async Task LoadMetadataDialogAsync()
	{
		if (_ws != null)
		{
			string text = Il2CppLocator.CandidatePaths(_ws.Image.Path.Split("!/")[0]).Select(Path.GetDirectoryName).FirstOrDefault((string d) => d != null && Directory.Exists(d));
			OpenFileDialog openFileDialog = new OpenFileDialog
			{
				Title = "Select global-metadata.dat",
				Filter = "Unity metadata (global-metadata.dat)|global-metadata.dat|Data files (*.dat)|*.dat|All files (*.*)|*.*",
				InitialDirectory = (text ?? _settings.LastFolder)
			};
			if (openFileDialog.ShowDialog(this) == true)
			{
				await AttachMetadataFromAsync(openFileDialog.FileName);
			}
		}
	}

	public async Task DeobfuscateMetadataAsync()
	{
		if (_ws != null && RequirePro("Deobfuscating BeeByte/Mfuscator metadata"))
		{
			OpenFileDialog openFileDialog = new OpenFileDialog
			{
				Title = "Select global-metadata.dat to deobfuscate",
				Filter = "Unity metadata (global-metadata.dat)|global-metadata.dat|Data files (*.dat)|*.dat|All files (*.*)|*.*"
			};
			if (openFileDialog.ShowDialog(this) == true)
			{
				await AttachMetadataFromAsync(openFileDialog.FileName);
			}
		}
	}

	private async Task<(ApplyStats Stats, MetadataRecoveryReport Report)?> RepairAndAttachMetadataAsync(Workspace ws, byte[]? embeddedBytes, string path, string originalError, IProgress<string> progress)
	{
		SetBusy(busy: true, "Repairing obfuscated metadata locally...");
		byte[] metadataBytes;
		if (embeddedBytes != null)
		{
			metadataBytes = embeddedBytes;
		}
		else
		{
			try
			{
				metadataBytes = await File.ReadAllBytesAsync(path);
			}
			catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
			{
				SetBusy(busy: false, "Metadata not attached");
				MessageBox.Show(this, ex.Message, "Cannot use this metadata", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				return null;
			}
		}
		(byte[] Data, MetadataRecoveryReport Report)? repaired = await ProApiClient.RepairMetadataAsync(metadataBytes);
		if (ws != _ws)
		{
			return null;
		}
		if (!repaired.HasValue)
		{
			SetBusy(busy: false, "Metadata not attached");
			MessageBox.Show(this, ProApiClient.LastError ?? originalError, "Cannot use this metadata", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return null;
		}
		Result<ApplyStats> result = await ws.AttachMetadataAsync(repaired.Value.Data, path, default(CancellationToken), progress);
		if (ws != _ws)
		{
			return null;
		}
		if (!result.IsOk)
		{
			SetBusy(busy: false, "Metadata not attached");
			MessageBox.Show(this, ProApiClient.LastError ?? result.Error, "Cannot use this metadata", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return null;
		}
		ws.MarkMetadataRecovered(repaired.Value.Report);
		return (result.Value, repaired.Value.Report);
	}

	private async Task AttachMetadataFromAsync(string path)
	{
		if (_ws == null)
		{
			return;
		}
		Workspace ws = _ws;
		int generation = ++_loadGeneration;
		Progress<string> progress = new Progress<string>(delegate(string m)
		{
			if (generation == _loadGeneration)
			{
				StatusState.Text = m;
			}
		});
		SetBusy(busy: true, "Attaching metadata...");
		try
		{
			Result<ApplyStats> result = await ws.AttachMetadataFileAsync(path, default(CancellationToken), progress);
			if (ws != _ws)
			{
				return;
			}
			if (!result.IsOk)
			{
				(ApplyStats, MetadataRecoveryReport)? tuple = await RepairAndAttachMetadataAsync(ws, ws.MetadataBytes, path, result.Error, progress);
				if (!tuple.HasValue)
				{
					return;
				}
				result = Result<ApplyStats>.Ok(tuple.Value.Item1);
			}
			ApplyStats value = result.Value;
			CloseTabsOfStaleFunctions();
			foreach (IDocumentView document in Documents)
			{
				document.RefreshContent();
			}
			Sidebar.Attach(ws);
			UpdateIl2CppStatus();
			MetaBanner.Visibility = Visibility.Collapsed;
			if (Environment.GetEnvironmentVariable("CPPSPY_SHOT") == null)
			{
				MetadataRecoveryReport metadataRecoveryReport = _ws?.MetadataRecovery;
				if (metadataRecoveryReport != null && metadataRecoveryReport.Recovered)
				{
					ShowRecoveryNotice();
				}
				else
				{
					Il2CppProgram il2CppProgram = _ws?.Il2Cpp;
					if (il2CppProgram != null && il2CppProgram.LooksBeeByteObfuscated)
					{
						ShowBeeByteNotice();
					}
				}
			}
			_settings.LastFolder = Path.GetDirectoryName(path);
			SetBusy(busy: false, $"Metadata attached: {value.MethodsNamed:N0} methods and {value.GenericsNamed:N0} generic instantiations named" + ((value.FunctionsCreated > 0) ? $", {value.FunctionsCreated:N0} functions created" : "") + ". Building search index...");
			await ws.BuildSearchIndexAsync();
			if (ws == _ws)
			{
				StatusState.Text = "Ready";
			}
		}
		catch (Exception ex)
		{
			SetBusy(busy: false, "Error");
			MessageBox.Show(this, ex.ToString(), "Unexpected error", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private void CloseTabsOfStaleFunctions()
	{
		foreach (TabEntry item in _tabs.Values.Where((TabEntry t) => t.Content is FunctionDocument).ToList())
		{
			FunctionDocument functionDocument = (FunctionDocument)item.Content;
			item.Title.Text = functionDocument.Title;
		}
	}

	private void SaveRepairedMetadata()
	{
		Il2CppProgram il2CppProgram = _ws?.Il2Cpp;
		if (il2CppProgram == null)
		{
			return;
		}
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			Title = "Save repaired global-metadata.dat",
			Filter = "Unity metadata (global-metadata.dat)|global-metadata.dat|All files (*.*)|*.*",
			FileName = "global-metadata.repaired.dat"
		};
		if (saveFileDialog.ShowDialog(this) != true)
		{
			return;
		}
		try
		{
			File.WriteAllBytes(saveFileDialog.FileName, il2CppProgram.Meta.Data);
			StatusState.Text = "Saved " + Path.GetFileName(saveFileDialog.FileName);
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
			MessageBox.Show(this, ex.Message, "Cannot write file", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private void ShowRecoveryNotice()
	{
		MetadataRecoveryReport metadataRecoveryReport = _ws?.MetadataRecovery;
		if (metadataRecoveryReport != null && metadataRecoveryReport.Recovered)
		{
			string messageBoxText = "This game's metadata is obfuscated, so it was repaired automatically:\n\n  - " + string.Join("\n  - ", metadataRecoveryReport.Notes) + "\n\nUse IL2CPP > Save Repaired global-metadata.dat to export a clean copy for other tools.";
			MessageBox.Show(this, messageBoxText, "Obfuscated metadata repaired", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
	}

	private void ShowBeeByteNotice()
	{
		MessageBox.Show(this, "This build looks BeeByte-obfuscated: private fields, methods and locals were renamed to meaningless capital letters (e.g. BBNBHKBDFMB) at compile time.\n\nUnlike the encrypted-metadata obfuscators CPPSpy repairs, BeeByte doesn't touch the metadata itself - there's no mapping left to recover, so nothing needed fixing to parse this file.\n\nField names that look BeeByte-shaped are instead shown with a name guessed from their type (e.g. \"obiActor\" for an ObiActor field), with the original kept in a \"// was ...\" comment next to the declaration. These are suggestions, not real names - method names are left alone since there's no reliable signal to guess them from.", "BeeByte-obfuscated names detected", MessageBoxButton.OK, MessageBoxImage.Asterisk);
	}

	private async Task ExportAllScriptsAsync()
	{
		Il2CppProgram il2CppProgram = _ws?.Il2Cpp;
		if (il2CppProgram != null)
		{
			await ExportScriptTypeDefsAsync(ExplorerBuilder.AllScriptTypeDefs(il2CppProgram));
		}
	}

	private async Task ScanAntiCheatAsync()
	{
		Il2CppProgram p = _ws?.Il2Cpp;
		if (p == null)
		{
			return;
		}
		IReadOnlyList<int> typeDefs = ExplorerBuilder.AllScriptTypeDefs(p);
		Workspace ws = _ws;
		SetBusy(busy: true, "Scanning for anti-cheat checks...");
		Progress<string> progress = new Progress<string>(delegate(string m)
		{
			if (ws == _ws)
			{
				StatusState.Text = m;
			}
		});
		List<AntiCheatFinding> list;
		try
		{
			list = await ProApiClient.AntiCheatScanAsync(ws, typeDefs, progress);
		}
		catch (Exception ex) when (((ex is HttpRequestException || ex is TaskCanceledException || ex is IOException) ? 1 : 0) != 0)
		{
			list = null;
			ProApiClient.SetLastErrorForUi(ex.Message);
		}
		if (ws == _ws)
		{
			if (list == null)
			{
				SetBusy(busy: false, "Scan failed");
				MessageBox.Show(this, ProApiClient.LastError ?? "Couldn't reach CPPSpy Pro to run the scan. Check your internet connection and Pro access.", "Cannot scan", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				return;
			}
			SetBusy(busy: false, $"Anti-cheat scan: {list.Count:N0} finding(s)");
			OpenAntiCheatResults(p, list);
		}
	}

	private void OpenAntiCheatResults(Il2CppProgram p, List<AntiCheatFinding> findings)
	{
		if (_tabs.TryGetValue("anticheat", out TabEntry value))
		{
			Tabs.Items.Remove(value.Tab);
			_tabs.Remove("anticheat");
		}
		OpenDoc("anticheat", delegate
		{
			AntiCheatResultsView antiCheatResultsView = new AntiCheatResultsView(p, findings);
			antiCheatResultsView.NavigateToMethod += delegate(int mi)
			{
				OpenMethod(mi);
			};
			return ((UIElement Content, string Title))(Content: antiCheatResultsView, Title: $"Anti-Cheat Scan ({findings.Count})");
		}, preview: false);
	}

	private async Task ExportSelectedScriptsAsync(IReadOnlyList<ExplorerNode> nodes)
	{
		if (RequirePro("Exporting scripts"))
		{
			List<int> list = (from t in nodes.Select((ExplorerNode n) => n.Tag).OfType<ScriptTag>()
				select t.TypeDef).Distinct().ToList();
			if (list.Count > 0)
			{
				await ExportScriptTypeDefsAsync(list);
			}
		}
	}

	private async Task ExportScriptTypeDefsAsync(IReadOnlyList<int> typeDefs)
	{
		Il2CppProgram p = _ws?.Il2Cpp;
		if (p == null)
		{
			return;
		}
		MethodDecompiler dec = _ws.Decompiler;
		if (dec == null || typeDefs.Count == 0)
		{
			return;
		}
		(string, bool)? tuple = ExportScriptsDialog.Ask(this, typeDefs.Count, _settings.LastFolder);
		if (!tuple.HasValue)
		{
			return;
		}
		(string Folder, bool IncludeBodies) c = tuple.GetValueOrDefault();
		Workspace ws = _ws;
		SetBusy(busy: true, "Exporting scripts...");
		Progress<string> progress = new Progress<string>(delegate(string m)
		{
			StatusState.Text = m;
		});
		try
		{
			Result<ScriptExportResult> result = await Task.Run(() => ScriptExporter.ExportScripts(p, dec, typeDefs, c.Folder, c.IncludeBodies, progress));
			if (ws != _ws)
			{
				return;
			}
			if (!result.IsOk)
			{
				SetBusy(busy: false, "Export failed");
				MessageBox.Show(this, result.Error, "Cannot export", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				return;
			}
			_settings.LastFolder = c.Folder;
			ScriptExportResult value = result.Value;
			string text = $"Exported {value.Count:N0} script{((value.Count == 1) ? "" : "s")} to {PathDisplay.Mask(c.Folder)}";
			if (value.Errors.Count > 0)
			{
				text += $" ({value.Errors.Count} failed)";
			}
			SetBusy(busy: false, text);
			if (value.Errors.Count > 0)
			{
				string text2 = ((value.Errors.Count > 20) ? $"\n... and {value.Errors.Count - 20} more" : "");
				MessageBox.Show(this, string.Join("\n", value.Errors.Take(20)) + text2, "Some scripts could not be exported", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
			SetBusy(busy: false, "Export failed");
			MessageBox.Show(this, ex.Message, "Cannot write files", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private async Task ExportDumpAsync()
	{
		Il2CppProgram p = _ws?.Il2Cpp;
		if (p == null)
		{
			return;
		}
		SaveFileDialog dlg = new SaveFileDialog
		{
			Title = "Export C# dump",
			Filter = "C# source (*.cs)|*.cs",
			FileName = "dump.cs"
		};
		if (dlg.ShowDialog(this) != true)
		{
			return;
		}
		SetBusy(busy: true, "Exporting dump.cs...");
		Progress<string> progress = new Progress<string>(delegate(string m)
		{
			StatusState.Text = m;
		});
		try
		{
			await Task.Run(delegate
			{
				using StreamWriter w = new StreamWriter(dlg.FileName, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				Il2CppExporter.WriteDump(p, w, null, progress);
			});
			SetBusy(busy: false, "Exported " + Path.GetFileName(dlg.FileName));
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
			SetBusy(busy: false, "Export failed");
			MessageBox.Show(this, ex.Message, "Cannot write file", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private void ExportText(string defaultName, string title, string filter, Func<Workspace, string> generate)
	{
		if (_ws == null)
		{
			return;
		}
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			Title = "Export " + title,
			Filter = filter,
			FileName = defaultName
		};
		if (saveFileDialog.ShowDialog(this) != true)
		{
			return;
		}
		try
		{
			File.WriteAllText(saveFileDialog.FileName, generate(_ws), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			StatusState.Text = "Exported " + Path.GetFileName(saveFileDialog.FileName);
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
			MessageBox.Show(this, ex.Message, "Cannot write file", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	public MainWindow()
	{
		InitializeComponent();
		base.Width = Math.Clamp(_settings.WindowWidth, base.MinWidth, SystemParameters.WorkArea.Width);
		base.Height = Math.Clamp(_settings.WindowHeight, base.MinHeight, SystemParameters.WorkArea.Height);
		if (_settings.WindowMaximized)
		{
			base.WindowState = WindowState.Maximized;
		}
		SidebarColumn.Width = new GridLength(Math.Clamp(_settings.SidebarWidth, 220.0, 700.0));
		_xrefWidth = new GridLength(Math.Clamp(_settings.XRefWidth, 220.0, 700.0));
		XRefColumn.Width = _xrefWidth;
		RegisterCommands();
		Sidebar.NodeActivated += ActivateNode;
		Sidebar.ExportScriptsRequested += async delegate(IReadOnlyList<ExplorerNode> nodes)
		{
			await ExportSelectedScriptsAsync(nodes);
		};
		XRefs.Navigate += delegate(ulong addr)
		{
			NavigateTo(addr);
		};
		Welcome.OpenRequested += async delegate
		{
			await OpenBinaryDialogAsync();
		};
		Welcome.OpenProjectRequested += async delegate
		{
			await OpenProjectDialogAsync();
		};
		Welcome.RecentRequested += async delegate(string path)
		{
			await OpenPathAsync(path);
		};
		ConsolePane.Attach(null);
		UpdateProjectStatus();
		RefreshRecentMenu();
		Welcome.SetRecent(_settings.Recent);
		ApplyThemeSetting(_settings.Theme);
		if (!_settings.ShowXRefs)
		{
			XRefMenu.IsChecked = false;
			ApplyXRefVisibility();
		}
		RefreshProMenu();
		base.Loaded += async delegate
		{
			ThemeBus.Update(this);
			await ProGate.CheckInAsync();
			RefreshProMenu();
			string[] args = Environment.GetCommandLineArgs();
			if (args.Length > 1 && File.Exists(args[1]))
			{
				await OpenPathAsync(args[1]);
			}
			if (args.Length > 2 && File.Exists(args[2]) && _ws != null)
			{
				await AttachMetadataFromAsync(args[2]);
			}
			await DevScreenshotIfRequestedAsync();
		};
		base.ContentRendered += delegate
		{
			ThemeBus.Update(this);
		};
	}

	private void RegisterCommands()
	{
		Bind(ApplicationCommands.Open, async delegate
		{
			await OpenBinaryDialogAsync();
		});
		Bind(AppCommands.OpenProject, async delegate
		{
			await OpenProjectDialogAsync();
		});
		Bind(ApplicationCommands.Save, delegate
		{
			SaveProject();
		}, () => HasImage);
		Bind(ApplicationCommands.SaveAs, delegate
		{
			SaveProjectAs();
		}, () => HasImage);
		Bind(AppCommands.CloseTab, CloseCurrentTab, () => Tabs.Items.Count > 0);
		Bind(AppCommands.ExportPatched, delegate
		{
			if (RequirePro("Patch-and-export"))
			{
				ExportPatched();
			}
		}, () => HasImage);
		Bind(AppCommands.Jump, Jump, () => HasImage);
		Bind(AppCommands.GoToAnything, GoToAnything, () => HasImage);
		Bind(AppCommands.CommandPalette, ShowCommandPalette);
		Bind(AppCommands.Search, ShowSearch, () => HasImage);
		Bind(AppCommands.Back, delegate
		{
			GoBack();
		}, () => _history.CanGoBack);
		Bind(AppCommands.Forward, delegate
		{
			GoForward();
		}, () => _history.CanGoForward);
		Bind(AppCommands.FocusNavigator, delegate
		{
			Sidebar.FocusFilter();
		});
		Bind(AppCommands.Cfg, delegate
		{
			if (RequirePro("The control flow graph"))
			{
				CurrentFunctionDocument()?.ShowView("graph");
			}
		}, () => CurrentFunctionDocument() != null);
		Bind(AppCommands.ExportDot, delegate
		{
			if (RequirePro("Exporting the CFG"))
			{
				ExportDot();
			}
		}, () => CurrentFunction() != null);
		Bind(AppCommands.Symbols, OpenSymbols, () => HasImage);
		Bind(AppCommands.LoadMetadata, async delegate
		{
			await LoadMetadataDialogAsync();
		}, () => HasImage);
		Bind(AppCommands.SaveRepairedMetadata, SaveRepairedMetadata, () => _ws?.Il2Cpp != null && (_ws.MetadataRecovery?.Recovered ?? false));
		Bind(AppCommands.DeobfuscateMetadata, async delegate
		{
			await DeobfuscateMetadataAsync();
		}, () => _ws != null);
		Bind(AppCommands.ShowScripts, delegate
		{
			if (RequirePro("Decompiling scripts"))
			{
				Sidebar.SelectTab(SidebarTab.Scripts);
			}
		}, () => _ws?.Il2Cpp != null);
		Bind(AppCommands.ExportAllScripts, async delegate
		{
			if (RequirePro("Exporting scripts"))
			{
				await ExportAllScriptsAsync();
			}
		}, () => _ws?.Il2Cpp != null);
		Bind(AppCommands.ScanAntiCheat, async delegate
		{
			if (RequirePro("The Anti-Cheat Scanner"))
			{
				await ScanAntiCheatAsync();
			}
		}, () => _ws?.Il2Cpp != null);
		Bind(AppCommands.ExportDump, async delegate
		{
			await ExportDumpAsync();
		}, () => _ws?.Il2Cpp != null);
		Bind(AppCommands.ExportScript, delegate
		{
			ExportText("script.json", "Il2CppDumper script.json", "JSON (*.json)|*.json", (Workspace ws) => Il2CppExporter.ScriptJson(ws.Image));
		}, () => _ws?.Il2Cpp != null);
		Bind(AppCommands.ExportIda, delegate
		{
			ExportText("il2cpp_names_ida.py", "IDA names script", "Python (*.py)|*.py", (Workspace ws) => Il2CppExporter.IdaScript(ws.Image));
		}, () => _ws?.Il2Cpp != null);
		Bind(AppCommands.ExportGhidra, delegate
		{
			ExportText("il2cpp_names_ghidra.py", "Ghidra names script", "Python (*.py)|*.py", (Workspace ws) => Il2CppExporter.GhidraScript(ws.Image));
		}, () => _ws?.Il2Cpp != null);
		Bind(AppCommands.Console, delegate
		{
			if (RequirePro("The scripting console"))
			{
				ToggleConsole();
			}
		});
		Bind(AppCommands.RunScript, async delegate
		{
			if (RequirePro("Running scripts"))
			{
				await RunScriptAsync();
			}
		}, () => HasImage);
		Bind(AppCommands.RevertPatches, RevertPatches, delegate
		{
			Workspace? ws = _ws;
			return ws != null && ws.Image.Patches.Count > 0;
		});
		Bind(AppCommands.ShowFunctions, delegate
		{
			Sidebar.SelectTab(SidebarTab.Functions);
		}, () => HasImage);
		Bind(AppCommands.ShowTypes, delegate
		{
			Sidebar.SelectTab(SidebarTab.Types);
		}, () => _ws?.Il2Cpp != null);
		Bind(AppCommands.ShowStrings, delegate
		{
			Sidebar.SelectTab(SidebarTab.Strings);
		}, () => HasImage);
		Bind(AppCommands.ShowBinary, delegate
		{
			Sidebar.SelectTab(SidebarTab.Binary);
		}, () => HasImage);
		Bind(AppCommands.ActivateLicense, ActivateLicenseDialog, () => !ProGate.IsPro);
		Bind(AppCommands.DeactivateLicense, DeactivateLicenseDialog, () => ProGate.IsPro);
		void Bind(ICommand cmd, Action run, Func<bool>? can = null)
		{
			base.CommandBindings.Add(new CommandBinding(cmd, delegate
			{
				run();
			}, delegate(object _, CanExecuteRoutedEventArgs e)
			{
				e.CanExecute = can?.Invoke() ?? true;
			}));
		}
	}

	private bool RequirePro(string feature)
	{
		if (ProGate.IsPro)
		{
			return true;
		}
		if (MessageBox.Show(this, feature + " is a CPPSpy Pro feature.\n\nActivate a license now?", "Pro feature", MessageBoxButton.YesNo, MessageBoxImage.Asterisk) == MessageBoxResult.Yes)
		{
			ActivateLicenseDialog();
		}
		return false;
	}

	public void PromptActivatePro()
	{
		ActivateLicenseDialog();
	}

	private void ActivateLicenseDialog()
	{
		if (ActivateDialog.Ask(this))
		{
			MessageBox.Show(this, "Pro is active - thanks for supporting CPPSpy!", "CPPSpy Pro", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			RefreshProMenu();
		}
	}

	private void DeactivateLicenseDialog()
	{
		if (MessageBox.Show(this, "Deactivate the Pro license on this machine? You'll need to request access again to turn it back on.", "Deactivate license", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
		{
			ProGate.Deactivate();
			RefreshProMenu();
		}
	}

	private void RefreshProMenu()
	{
		ActivateMenuItem.Visibility = (ProGate.IsPro ? Visibility.Collapsed : Visibility.Visible);
		DeactivateMenuItem.Visibility = ((!ProGate.IsPro) ? Visibility.Collapsed : Visibility.Visible);
		MenuItem deactivateMenuItem = DeactivateMenuItem;
		LicenseInfo current = ProGate.Current;
		deactivateMenuItem.Header = (((object)current != null) ? ("Deactivate License (" + current.Tier + ")") : "Deactivate License");
	}

	private async Task OpenBinaryDialogAsync()
	{
		OpenFileDialog obj = new OpenFileDialog
		{
			Title = "Open ARM64 library or Android package",
			Filter = "Libraries and packages (*.so;*.apk;*.aab)|*.so;*.apk;*.aab|CPPSpy projects (*.cppspy)|*.cppspy|All files (*.*)|*.*"
		};
		string lastFolder = _settings.LastFolder;
		obj.InitialDirectory = ((lastFolder != null && Directory.Exists(lastFolder)) ? lastFolder : null);
		OpenFileDialog openFileDialog = obj;
		if (openFileDialog.ShowDialog(this) == true)
		{
			await OpenPathAsync(openFileDialog.FileName);
		}
	}

	private async Task OpenProjectDialogAsync()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = "Open CPPSpy project",
			Filter = "CPPSpy projects (*.cppspy)|*.cppspy|All files (*.*)|*.*"
		};
		if (openFileDialog.ShowDialog(this) == true)
		{
			await OpenPathAsync(openFileDialog.FileName);
		}
	}

	private void OnDragOver(object sender, DragEventArgs e)
	{
		e.Effects = (e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None);
		e.Handled = true;
	}

	private async void OnDrop(object sender, DragEventArgs e)
	{
		if (e.Data.GetData(DataFormats.FileDrop) is string[] array && array.Length > 0)
		{
			string meta = array.FirstOrDefault((string f) => f.EndsWith(".dat", StringComparison.OrdinalIgnoreCase));
			string text = array.FirstOrDefault((string f) => !f.EndsWith(".dat", StringComparison.OrdinalIgnoreCase));
			if (text != null)
			{
				await OpenPathAsync(text);
			}
			if (meta != null && _ws != null)
			{
				await AttachMetadataFromAsync(meta);
			}
		}
	}

	private async Task OpenPathAsync(string path)
	{
		if (!ConfirmCloseWorkspace())
		{
			return;
		}
		int generation = ++_loadGeneration;
		Progress<string> progress = new Progress<string>(delegate(string m)
		{
			if (generation == _loadGeneration)
			{
				StatusState.Text = m;
			}
		});
		SetBusy(busy: true, "Opening " + Path.GetFileName(path) + "...");
		try
		{
			Result<Workspace> result = await Workspace.OpenAsync(path, Prompts, default(CancellationToken), progress);
			if (generation != _loadGeneration)
			{
				if (result.IsOk)
				{
					result.Value.Dispose();
				}
				return;
			}
			if (!result.IsOk)
			{
				MessageBox.Show(this, result.Error, "Cannot open file", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				SetBusy(busy: false, "Ready");
				return;
			}
			bool num = result.Value.NeedsMetadata && result.Value.MetadataBytes != null;
			ShowWorkspace(result.Value);
			_settings.AddRecent(path);
			_settings.Save();
			RefreshRecentMenu();
			Welcome.SetRecent(_settings.Recent);
			if (num)
			{
				Workspace ws = _ws;
				if (ws != null)
				{
					await AttachMetadataFromAsync(ws.MetadataPath ?? "embedded global-metadata.dat");
					return;
				}
			}
			BinaryImage image = _ws.Image;
			SetBusy(busy: false, $"Loaded: {image.Functions.Count:N0} functions, {image.Strings.Count:N0} strings, {image.XRefs.Count:N0} cross-references. Building search index...");
			await _ws.BuildSearchIndexAsync();
			if (generation == _loadGeneration)
			{
				StatusState.Text = ((_ws.Search?.InstructionsIndexed ?? false) ? "Ready" : "Ready (instruction search skipped: large library)");
			}
		}
		catch (Exception ex)
		{
			MessageBox.Show(this, ex.ToString(), "Unexpected error", MessageBoxButton.OK, MessageBoxImage.Hand);
			SetBusy(busy: false, "Error");
		}
	}

	private void SetBusy(bool busy, string state)
	{
		Busy.Visibility = ((!busy) ? Visibility.Collapsed : Visibility.Visible);
		StatusState.Text = state;
	}

	private void ShowWorkspace(Workspace ws)
	{
		_search?.Close();
		_search = null;
		_ws?.Dispose();
		_ws = ws;
		ws.Project.Changed += UpdateProjectStatus;
		CloseAllTabs();
		_history.Clear();
		BinaryImage image = ws.Image;
		base.Title = "CPPSpy - " + Path.GetFileName(image.Path.Split("!/")[^1]);
		StatusFile.Text = Path.GetFileName(image.Path.Split("!/")[^1]);
		StatusArch.Text = image.Arch;
		StatusAddr.Text = "";
		XRefs.Clear();
		ConsolePane.Attach(ws);
		UpdateProjectStatus();
		UpdateIl2CppStatus();
		Sidebar.Attach(ws);
		MetaBanner.Visibility = ((!ws.NeedsMetadata || _bannerDismissed) ? Visibility.Collapsed : Visibility.Visible);
		MetadataRecoveryReport metadataRecovery = ws.MetadataRecovery;
		if (metadataRecovery != null && metadataRecovery.Recovered && Environment.GetEnvironmentVariable("CPPSPY_SHOT") == null)
		{
			base.Dispatcher.BeginInvoke(new Action(ShowRecoveryNotice), DispatcherPriority.ApplicationIdle);
		}
		ThemeBus.Update(this);
	}

	private void OnDismissBanner(object sender, RoutedEventArgs e)
	{
		_bannerDismissed = true;
		MetaBanner.Visibility = Visibility.Collapsed;
	}

	private void UpdateIl2CppStatus()
	{
		Il2CppProgram il2CppProgram = _ws?.Il2Cpp;
		if (il2CppProgram != null)
		{
			TextBlock statusIl2Cpp = StatusIl2Cpp;
			string obj = $"IL2CPP v{il2CppProgram.Meta.Version} · {il2CppProgram.Types.Length:N0} types";
			MetadataRecoveryReport metadataRecovery = _ws.MetadataRecovery;
			statusIl2Cpp.Text = obj + ((metadataRecovery != null && metadataRecovery.Recovered) ? " · repaired" : "");
		}
		else
		{
			TextBlock statusIl2Cpp2 = StatusIl2Cpp;
			Workspace? ws = _ws;
			statusIl2Cpp2.Text = ((ws != null && ws.NeedsMetadata) ? "IL2CPP: no metadata" : "");
		}
	}

	private void UpdateProjectStatus()
	{
		if (_ws == null)
		{
			StatusProject.Text = "No project";
			return;
		}
		string filePath = _ws.Project.FilePath;
		string text = ((filePath != null) ? Path.GetFileName(filePath) : "unsaved project");
		int count = _ws.Image.Patches.Count;
		StatusProject.Text = text + (_ws.HasUnsavedChanges ? " *" : "") + ((count > 0) ? $"  |  {count} patch(es)" : "");
	}

	private void RefreshRecentMenu()
	{
		RecentMenu.Items.Clear();
		foreach (string item in _settings.Recent.Take(10))
		{
			MenuItem menuItem = new MenuItem
			{
				Header = PathDisplay.Mask(item).Replace("_", "__")
			};
			string p = item;
			menuItem.Click += async delegate
			{
				if (File.Exists(p))
				{
					await OpenPathAsync(p);
				}
				else
				{
					MessageBox.Show(this, "That file no longer exists.", "Open recent");
				}
			};
			RecentMenu.Items.Add(menuItem);
		}
		RecentMenu.IsEnabled = RecentMenu.Items.Count > 0;
	}

	private bool SaveProject()
	{
		if (_ws != null)
		{
			if (_ws.Project.FilePath == null)
			{
				return SaveProjectAs();
			}
			return true;
		}
		return false;
	}

	private bool SaveProjectAs()
	{
		if (_ws == null)
		{
			return false;
		}
		string text = _ws.ArchivePath ?? _ws.Image.Path;
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			Title = "Save CPPSpy project",
			Filter = "CPPSpy projects (*.cppspy)|*.cppspy",
			FileName = Path.GetFileName(text.Split("!/")[0]) + ".cppspy",
			InitialDirectory = Path.GetDirectoryName(text.Split("!/")[0])
		};
		if (saveFileDialog.ShowDialog(this) != true)
		{
			return false;
		}
		Result<bool> result = _ws.SaveProjectAs(saveFileDialog.FileName);
		if (!result.IsOk)
		{
			MessageBox.Show(this, result.Error, "Cannot save project", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return false;
		}
		UpdateProjectStatus();
		StatusState.Text = "Project saved";
		return true;
	}

	private bool ConfirmCloseWorkspace()
	{
		if (!_devShotDone)
		{
			Workspace ws = _ws;
			if (ws != null && ws.HasUnsavedChanges)
			{
				return MessageBox.Show(this, "The project has comments, renames or patches that are not saved.\nSave the project first?", "Unsaved project", MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
				{
					MessageBoxResult.Yes => SaveProjectAs(), 
					MessageBoxResult.No => true, 
					_ => false, 
				};
			}
		}
		return true;
	}

	private void OnClosing(object? sender, CancelEventArgs e)
	{
		if (!ConfirmCloseWorkspace())
		{
			e.Cancel = true;
			return;
		}
		_settings.WindowMaximized = base.WindowState == WindowState.Maximized;
		if (base.WindowState == WindowState.Normal)
		{
			_settings.WindowWidth = base.Width;
			_settings.WindowHeight = base.Height;
		}
		if (SidebarColumn.Width.Value > 0.0)
		{
			_settings.SidebarWidth = SidebarColumn.Width.Value;
		}
		_settings.ShowXRefs = XRefMenu.IsChecked;
		if (XRefMenu.IsChecked && XRefColumn.Width.Value > 0.0)
		{
			_settings.XRefWidth = XRefColumn.Width.Value;
		}
		_settings.Save();
		_ws?.Dispose();
	}

	private void ExportPatched()
	{
		if (_ws != null && (_ws.Image.Patches.Count != 0 || MessageBox.Show(this, "No patches have been applied. Export an unmodified copy anyway?", "Export", MessageBoxButton.YesNo) == MessageBoxResult.Yes))
		{
			string path = _ws.Image.Path.Split("!/")[^1];
			SaveFileDialog saveFileDialog = new SaveFileDialog
			{
				Title = "Export patched shared object",
				Filter = "Shared objects (*.so)|*.so|All files (*.*)|*.*",
				FileName = Path.GetFileNameWithoutExtension(path) + ".patched" + Path.GetExtension(path)
			};
			if (saveFileDialog.ShowDialog(this) == true)
			{
				Result<bool> result = Patcher.Export(_ws.Image, saveFileDialog.FileName);
				StatusState.Text = (result.IsOk ? $"Exported {Path.GetFileName(saveFileDialog.FileName)} ({_ws.Image.Patches.Count} patch(es))" : result.Error);
			}
		}
	}

	private void OnExit(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private void OnToggleXRefs(object sender, RoutedEventArgs e)
	{
		ApplyXRefVisibility();
	}

	private void ApplyXRefVisibility()
	{
		bool isChecked = XRefMenu.IsChecked;
		if (!isChecked && XRefColumn.Width.Value > 0.0)
		{
			_xrefWidth = XRefColumn.Width;
		}
		XRefColumn.Width = (isChecked ? _xrefWidth : new GridLength(0.0));
		GridSplitter xRefSplitter = XRefSplitter;
		Visibility visibility = (XRefs.Visibility = ((!isChecked) ? Visibility.Collapsed : Visibility.Visible));
		xRefSplitter.Visibility = visibility;
	}

	private void OnTheme(object sender, RoutedEventArgs e)
	{
		string text = ((sender == ThemeLight) ? "Light" : ((sender == ThemeDark) ? "Dark" : "System"));
		_settings.Theme = text;
		ApplyThemeSetting(text);
	}

	private void ApplyThemeSetting(string mode)
	{
		ThemeSystem.IsChecked = mode == "System";
		ThemeLight.IsChecked = mode == "Light";
		ThemeDark.IsChecked = mode == "Dark";
		Application.Current.ThemeMode = ((mode == "Light") ? ThemeMode.Light : ((mode == "Dark") ? ThemeMode.Dark : ThemeMode.System));
		base.Dispatcher.BeginInvoke((Action)delegate
		{
			ThemeBus.Update(this);
		}, DispatcherPriority.ContextIdle);
	}

	private void ToggleConsole()
	{
		bool flag = ConsoleRow.Height.Value == 0.0;
		ConsoleRow.Height = (flag ? new GridLength(230.0) : new GridLength(0.0));
		ConsoleSplitter.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (flag)
		{
			ConsolePane.FocusInput();
		}
	}

	private async Task RunScriptAsync()
	{
		if (_ws == null)
		{
			return;
		}
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = "Run C# script",
			Filter = "C# scripts (*.csx;*.cs)|*.csx;*.cs|All files (*.*)|*.*"
		};
		if (openFileDialog.ShowDialog(this) == true)
		{
			string code;
			try
			{
				code = await File.ReadAllTextAsync(openFileDialog.FileName);
			}
			catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
			{
				MessageBox.Show(this, ex.Message, "Cannot read script", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				return;
			}
			if (ConsoleRow.Height.Value == 0.0)
			{
				ToggleConsole();
			}
			await ConsolePane.RunAsync(code);
		}
	}

	private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
	{
		if (e.ChangedButton == MouseButton.XButton1 && _history.CanGoBack)
		{
			GoBack();
			e.Handled = true;
		}
		else if (e.ChangedButton == MouseButton.XButton2 && _history.CanGoForward)
		{
			GoForward();
			e.Handled = true;
		}
	}

	private void OnShortcuts(object sender, RoutedEventArgs e)
	{
		MessageBox.Show(this, "Navigation\n  Ctrl+P  Go to anything      Ctrl+Shift+P  Command palette\n  Ctrl+G  Jump to address     Ctrl+L  Filter sidebar\n  Alt+Left / Alt+Right  Back / Forward\n  Alt+1..4  Functions / Types / Strings / Binary\n\nCode\n  Ctrl+click  Follow a reference      F12  Go to definition\n  Ctrl+F  Find in the current view    Ctrl+wheel  Zoom\n\nAssembly view\n  F2  Rename function     ;  Comment     Ctrl+B  Bookmark     X  Cross-references\n  Enter  Follow call/branch   Ctrl+P (in a row: use the menu)  Patch\n\nWindows\n  Ctrl+O  Open     Ctrl+Shift+O  Open project     Ctrl+S  Save project     Ctrl+W  Close tab\n  Ctrl+`  Console     Ctrl+Shift+M  Load metadata", "Keyboard shortcuts");
	}

	private void OnAbout(object sender, RoutedEventArgs e)
	{
		MessageBox.Show(this, "CPPSpy 0.3\nReverse-engineering workbench for ARM64 Android libraries, with Unity IL2CPP support.\nOffline, open-source, no telemetry.\n\nBuilt by Vlsion (TMHModsLmao).", "About CPPSpy");
	}

	private string? ChooseFromList(string title, string prompt, IReadOnlyList<string> items)
	{
		ListChoiceDialog listChoiceDialog = new ListChoiceDialog(title, prompt, items)
		{
			Owner = this
		};
		if (listChoiceDialog.ShowDialog() != true)
		{
			return null;
		}
		return listChoiceDialog.Selected;
	}
}
