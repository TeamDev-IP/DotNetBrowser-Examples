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
using System.Text;
using DotNetBrowser.Browser;
using DotNetBrowser.Browser.Handlers;
using DotNetBrowser.Engine;
using DotNetBrowser.Geometry;
using DotNetBrowser.Handlers;
using DotNetBrowser.Js;
using DotNetBrowser.Net;
using DotNetBrowser.Net.Handlers;

namespace InjectObjectForScripting
{
    /// <summary>
    ///     This example demonstrates how to use InjectJsHandler for injecting "window.external"
    ///     object into the web page.
    /// </summary>
    internal class Program
    {
        private const string PageUrl = "https://www.example.com/";

        private static void Main()
        {
            EngineOptions.Builder builder = new EngineOptions.Builder();
            // Serve the page of this example from memory, so that the address
            // check in InjectJsHandler passes.
            builder.Schemes.Add(Scheme.Https,
                                new Handler<InterceptRequestParameters,
                                    InterceptRequestResponse>(ServePage));

            using (IEngine engine = EngineFactory.Create(builder.Build()))
            {
                using (IBrowser browser = engine.CreateBrowser())
                {
                    browser.Size = new Size(700, 500);

                    // #docfragment "InjectObjectForScripting"
                    // ObjectForScripting is your class with the methods that the page calls.
                    browser.InjectJsHandler = new Handler<InjectJsParameters>(args =>
                    {
                        // Inject the object only into the main frame of your own site.
                        // The trailing slash makes this match the exact scheme, host, and port.
                        if (!args.Frame.IsMain
                            || !args.Frame.Browser.Url.StartsWith("https://www.example.com/",
                                                                  StringComparison.Ordinal))
                        {
                            return;
                        }

                        IJsObject window = args.Frame.ExecuteJavaScript<IJsObject>("window").Result;
                        window.Properties["external"] = new ObjectForScripting();
                    });
                    // #enddocfragment "InjectObjectForScripting"

                    browser.Navigation.LoadUrl(PageUrl).Wait();

                    browser.MainFrame
                           .ExecuteJavaScript<IJsObject>("window.SetTitle();")
                           .Wait();

                    Console.WriteLine($"\tBrowser title: {browser.Title}");
                }
            }

            Console.WriteLine("Press any key to terminate...");
            Console.ReadKey();
        }

        private static InterceptRequestResponse ServePage(InterceptRequestParameters p)
        {
            if (p.UrlRequest.Url != PageUrl)
            {
                return InterceptRequestResponse.Proceed();
            }

            byte[] htmlBytes = Encoding.UTF8.GetBytes(@"<html>
                                     <body>
                                        <script type='text/javascript'>
                                            var SetTitle = function ()
                                            {
                                                 document.title = window.external.GetTitle();
                                            };
                                        </script>
                                     </body>
                                   </html>");

            UrlRequestJobOptions options = new UrlRequestJobOptions
            {
                Headers = { new HttpHeader("Content-Type", "text/html") }
            };
            UrlRequestJob job = p.Network.CreateUrlRequestJob(p.UrlRequest, options);
            job.Write(htmlBytes);
            job.Complete();
            return InterceptRequestResponse.Intercept(job);
        }

        public sealed class ObjectForScripting
        {
            public string GetTitle() => "Document title from .NET";
        }
    }
}
