using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using CppSpy.App.Services;
using CppSpy.Core;

namespace CppSpy.App.Dialogs;

public partial class ActivateDialog : Window
{
	private bool _busy;

	private ActivateDialog()
	{
		InitializeComponent();
	}

	public static bool Ask(Window owner)
	{
		ActivateDialog dlg = new ActivateDialog
		{
			Owner = owner
		};
		string text = LicenseStore.LoadRequestedUsername();
		if (text != null && text.Length > 0)
		{
			dlg.ShowPending(text, "Checking status...");
		}
		else
		{
			dlg.Loaded += delegate
			{
				dlg.UsernameBox.Focus();
			};
		}
		dlg.ShowDialog();
		return ProGate.IsPro;
	}

	private void ShowPending(string username, string status)
	{
		RequestPanel.Visibility = Visibility.Collapsed;
		PendingPanel.Visibility = Visibility.Visible;
		PendingText.Text = "Requested as \"" + username + "\". " + status;
		if (base.IsLoaded)
		{
			CheckAsync(username);
			return;
		}
		base.Loaded += async delegate
		{
			await CheckAsync(username);
		};
	}

	private async void OnRequest(object sender, RoutedEventArgs e)
	{
		if (_busy)
		{
			return;
		}
		string username = UsernameBox.Text.Trim();
		if (username.Length < 3)
		{
			ShowHint("Pick a username first.", error: true);
			return;
		}
		_busy = true;
		RequestButton.IsEnabled = false;
		ShowHint("Requesting...", error: false);
		Result<string> result = await ActivationClient.RequestAccessAsync(username);
		_busy = false;
		RequestButton.IsEnabled = true;
		if (!result.IsOk)
		{
			ShowHint(result.Error, error: true);
			return;
		}
		LicenseStore.SaveRequestedUsername(username);
		ShowHint("", error: false);
		ShowPending(username, "Waiting for approval.");
	}

	private async void OnCheck(object sender, RoutedEventArgs e)
	{
		string text = LicenseStore.LoadRequestedUsername();
		if (text != null && text.Length > 0)
		{
			await CheckAsync(text);
		}
	}

	private async Task CheckAsync(string username)
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		CheckButton.IsEnabled = false;
		ActivationClient.CheckResult checkResult = await ProGate.CheckInAsAsync(username);
		_busy = false;
		CheckButton.IsEnabled = true;
		switch (checkResult.Status)
		{
		case ActivationClient.Status.Approved:
			base.DialogResult = true;
			break;
		case ActivationClient.Status.Pending:
			PendingText.Text = "Requested as \"" + username + "\". Still waiting for approval.";
			break;
		case ActivationClient.Status.Denied:
			ShowHint("The request for \"" + username + "\" was denied.", error: true);
			OnReset(this, new RoutedEventArgs());
			break;
		case ActivationClient.Status.Revoked:
			if (checkResult.Reason == "offline")
			{
				ShowHint("Couldn't reach the access server. Check your internet connection and try again.", error: true);
				break;
			}
			ShowHint($"Access for \"{username}\" was revoked ({checkResult.Reason}).", error: true);
			OnReset(this, new RoutedEventArgs());
			break;
		default:
			ShowHint("No request found for \"" + username + "\".", error: true);
			OnReset(this, new RoutedEventArgs());
			break;
		}
	}

	private void OnReset(object sender, RoutedEventArgs e)
	{
		LicenseStore.SaveRequestedUsername("");
		RequestPanel.Visibility = Visibility.Visible;
		PendingPanel.Visibility = Visibility.Collapsed;
		UsernameBox.Text = "";
		UsernameBox.Focus();
	}

	private void ShowHint(string text, bool error)
	{
		Hint.Text = text;
		Hint.Foreground = (error ? Brushes.IndianRed : ((Brush)FindResource(SystemColors.GrayTextBrushKey)));
	}
}
