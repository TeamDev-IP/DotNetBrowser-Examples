#region Copyright

// Copyright © 2026, TeamDev. All rights reserved.
//
// Redistribution and use in source and/or binary forms, with or without
// modification, must retain the above copyright notice and the following
// disclaimer.
//
// THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
// "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
// LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
// A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
// OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
// SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
// LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
// DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
// THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
// (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
// OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

#endregion

using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using DotNetBrowser.Browser;
using DotNetBrowser.Browser.Events;
using DotNetBrowser.Capture;
using DotNetBrowser.Capture.Events;
using DotNetBrowser.Capture.Handlers;
using DotNetBrowser.Engine;
using DotNetBrowser.Handlers;

namespace ScreenSharing
{
    /// <summary>
    ///     This example demonstrates how to handle WebRTC screen sharing requests:
    ///     the app shows its own source picker, starts the session, and lets the
    ///     user stop it.
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly IEngine engine;
        private readonly IBrowser browser;
        private ISession session;

        public MainWindow()
        {
            engine = EngineFactory.Create(new EngineOptions.Builder
            {
                RenderingMode = RenderingMode.HardwareAccelerated
            }.Build());
            browser = engine.CreateBrowser();

            // The page asks to share the screen; the handler decides what to share.
            browser.Capture.StartSessionHandler =
                new Handler<StartSessionParameters, StartSessionResponse>(OnStartSession);
            browser.Capture.SessionStarted += OnSessionStarted;

            InitializeComponent();
            browserView.InitializeFrom(browser);

            string page = Path.Combine(AppContext.BaseDirectory, "share.html");
            browser.Navigation.LoadUrl(page);
        }

        private StartSessionResponse OnStartSession(StartSessionParameters parameters)
        {
            // If showing the picker fails, log the error and cancel the request.
            // An exception thrown from the handler cancels the request too.
            try
            {
                // The handler is called on a background thread: show the
                // picker on the UI thread and wait for the user's choice.
                return Dispatcher.Invoke(() =>
                {
                    // One session at a time, so the Stop button stops
                    // everything that is shared.
                    if (session != null)
                    {
                        return StartSessionResponse.Cancel();
                    }

                    SourcePicker picker = new SourcePicker(parameters) { Owner = this };
                    picker.ShowDialog();
                    return picker.Response;
                });
            }
            catch (Exception e)
            {
                Debug.WriteLine(e);
                return StartSessionResponse.Cancel();
            }
        }

        private void OnSessionStarted(object sender, SessionStartedEventArgs e)
        {
            e.Session.Stopped += OnSessionStopped;
            // In a narrow race, for example, a reload right after the start, the
            // session can end before this callback runs. The window then shows it,
            // and cancels later requests, until the user clicks Stop sharing.
            Dispatcher.BeginInvoke(() =>
            {
                session = e.Session;
                stopButton.IsEnabled = true;
                statusText.Text = $"Sharing \"{e.Session.Source.Name}\".";
            });
        }

        private void OnSessionStopped(object sender, SessionStoppedEventArgs e)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (session == e.Session)
                {
                    ClearSession();
                }
            });
        }

        private void ClearSession()
        {
            if (session == null)
            {
                return;
            }
            session = null;
            stopButton.IsEnabled = false;
            statusText.Text = "Sharing stopped.";
        }

        private void StopButton_Click(object sender, RoutedEventArgs e)
        {
            // Clear the state first, so a second click can't stop the session again.
            ISession current = session;
            ClearSession();
            // Stops the capture; the page's video track ends.
            current?.Stop();
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            browser.Dispose();
            engine.Dispose();
        }
    }
}
