#Region "Copyright"

' Copyright © 2026, TeamDev. All rights reserved.
' 
' Redistribution and use in source and/or binary forms, with or without
' modification, must retain the above copyright notice and the following
' disclaimer.
' 
' THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
' "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
' LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
' A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
' OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
' SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
' LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
' DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
' THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
' (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
' OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

#End Region

' This example demonstrates how to use the browser without UI: load a web
' page, read data from it, take a screenshot, and print the page to PDF.

' #docfragment "BrowserWithoutUi"
Imports System.IO
Imports System.Threading.Tasks
Imports DotNetBrowser.Browser
Imports DotNetBrowser.Browser.Handlers
Imports DotNetBrowser.Engine
Imports DotNetBrowser.Frames
Imports DotNetBrowser.Geometry
Imports DotNetBrowser.Handlers
Imports DotNetBrowser.Print.Handlers
Imports SkiaSharp

Module Program
    Sub Main()
        RunAsync().GetAwaiter().GetResult()
    End Sub

    Private Async Function RunAsync() As Task
        Dim options As EngineOptions = New EngineOptions.Builder With {
            .RenderingMode = RenderingMode.OffScreen
        }.Build()
        Using engine As IEngine = EngineFactory.Create(options)
            Using browser As IBrowser =
                engine.Profiles.Default.CreateBrowser()
                browser.Size = New Size(1280, 800)

                Await browser.Navigation.LoadUrl("https://example.com")

                ' Read data with JavaScript and with the DOM API.
                Dim frame As IFrame = browser.MainFrame
                Dim title As String =
                    Await frame.ExecuteJavaScript(Of String)("document.title")
                Dim text As String =
                    frame.Document.GetElementByTagName("p").InnerText
                Console.WriteLine($"{title}: {text}")

                ' Save a screenshot as PNG.
                Dim image As DotNetBrowser.Ui.Bitmap = browser.TakeImage()
                Dim info As New SKImageInfo(
                    CInt(image.Size.Width), CInt(image.Size.Height),
                    SKColorType.Bgra8888, SKAlphaType.Premul)
                Using skImage As SKImage =
                    SKImage.FromPixelCopy(info, image.Pixels.ToArray())
                    Using png As SKData =
                        skImage.Encode(SKEncodedImageFormat.Png, 100)
                        File.WriteAllBytes("page.png", png.ToArray())
                    End Using
                End Using

                ' Print the page to PDF without the print preview.
                Dim printed As New TaskCompletionSource(Of Boolean)()
                browser.RequestPrintHandler =
                    New Handler(Of RequestPrintParameters,
                                   RequestPrintResponse)(
                        Function(p) RequestPrintResponse.Print())
                browser.PrintHtmlContentHandler =
                    New Handler(Of PrintHtmlContentParameters,
                                   PrintHtmlContentResponse)(
                        Function(p)
                            Dim pdf = p.Printers.Pdf
                            pdf.PrintJob.Settings.PdfFilePath =
                                Path.GetFullPath("page.pdf")
                            AddHandler pdf.PrintJob.PrintCompleted,
                                Sub(s, e) printed.SetResult(
                                    e.IsCompletedSuccessfully)
                            Return PrintHtmlContentResponse.Print(pdf)
                        End Function)
                browser.MainFrame.Print()
                Dim saved As Boolean = Await printed.Task
                Console.WriteLine(If(saved, "PDF saved", "Printing failed"))
            End Using
        End Using
    End Function
End Module
' #enddocfragment "BrowserWithoutUi"
