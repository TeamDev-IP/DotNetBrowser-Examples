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

// This example demonstrates how to use the browser without UI: load a web
// page, read data from it, take a screenshot, and print the page to PDF.

// #docfragment "BrowserWithoutUi"
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DotNetBrowser.Browser;
using DotNetBrowser.Browser.Handlers;
using DotNetBrowser.Engine;
using DotNetBrowser.Geometry;
using DotNetBrowser.Handlers;
using DotNetBrowser.Print.Handlers;
using SkiaSharp;

using IEngine engine = EngineFactory.Create(new EngineOptions.Builder
{
    RenderingMode = RenderingMode.OffScreen
}.Build());
using IBrowser browser = engine.Profiles.Default.CreateBrowser();
browser.Size = new Size(1280, 800);

await browser.Navigation.LoadUrl("https://example.com");

// Read data with JavaScript and with the DOM API.
string title =
    await browser.MainFrame.ExecuteJavaScript<string>("document.title");
string text =
    browser.MainFrame.Document.GetElementByTagName("p").InnerText;
Console.WriteLine($"{title}: {text}");

// Save a screenshot as PNG.
DotNetBrowser.Ui.Bitmap image = browser.TakeImage();
var info = new SKImageInfo((int)image.Size.Width, (int)image.Size.Height,
                           SKColorType.Bgra8888, SKAlphaType.Premul);
using SKImage skImage = SKImage.FromPixelCopy(info, image.Pixels.ToArray());
using SKData png = skImage.Encode(SKEncodedImageFormat.Png, 100);
File.WriteAllBytes("page.png", png.ToArray());

// Print the page to PDF without the print preview.
var printed = new TaskCompletionSource<bool>();
browser.RequestPrintHandler =
    new Handler<RequestPrintParameters, RequestPrintResponse>(
        p => RequestPrintResponse.Print());
browser.PrintHtmlContentHandler =
    new Handler<PrintHtmlContentParameters, PrintHtmlContentResponse>(p =>
    {
        var pdf = p.Printers.Pdf;
        pdf.PrintJob.Settings.PdfFilePath = Path.GetFullPath("page.pdf");
        pdf.PrintJob.PrintCompleted +=
            (_, e) => printed.SetResult(e.IsCompletedSuccessfully);
        return PrintHtmlContentResponse.Print(pdf);
    });
browser.MainFrame.Print();
Console.WriteLine(await printed.Task ? "PDF saved" : "Printing failed");
// #enddocfragment "BrowserWithoutUi"
