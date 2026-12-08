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

Imports System
Imports System.Text
Imports DotNetBrowser.Browser
Imports DotNetBrowser.Browser.Handlers
Imports DotNetBrowser.Engine
Imports DotNetBrowser.Geometry
Imports DotNetBrowser.Handlers
Imports DotNetBrowser.Js
Imports DotNetBrowser.Net
Imports DotNetBrowser.Net.Handlers

Namespace InjectObjectForScripting
    ''' <summary>
    '''     This example demonstrates how to use InjectJsHandler for injecting "window.external"
    '''     object into the web page.
    ''' </summary>
    Friend Class Program
        Private Const PageUrl As String = "https://www.example.com/"

        Public Shared Sub Main()
            Try
                Dim builder As New EngineOptions.Builder()
                ' Serve the page of this example from memory, so that the address
                ' check in InjectJsHandler passes.
                builder.Schemes.Add(Scheme.Https,
                                    New Handler(Of InterceptRequestParameters, InterceptRequestResponse)(
                                        AddressOf ServePage))

                Using engine As IEngine = EngineFactory.Create(builder.Build())
                    Using browser As IBrowser = engine.CreateBrowser()

                        browser.Size = New Size(700, 500)

                        ' #docfragment "InjectObjectForScripting"
                        ' ObjectForScripting is your class with the methods that the page calls.
                        browser.InjectJsHandler = New Handler(Of InjectJsParameters)(Sub(args)
                            ' Inject the object only into the main frame of your own site.
                            ' The trailing slash makes this match the exact scheme, host, and port.
                            If Not args.Frame.IsMain OrElse
                               Not args.Frame.Browser.Url.StartsWith("https://www.example.com/",
                                                                     StringComparison.Ordinal) Then
                                Return
                            End If

                            Dim window As IJsObject = args.Frame.ExecuteJavaScript(Of IJsObject)("window").Result
                            window.Properties("external") = New ObjectForScripting()
                        End Sub)
                        ' #enddocfragment "InjectObjectForScripting"

                        browser.Navigation.LoadUrl(PageUrl).Wait()

                        browser.MainFrame.ExecuteJavaScript(Of IJsObject)("window.SetTitle();").Wait()

                        Console.WriteLine($"{vbTab}Browser title: {browser.Title}")
                    End Using
                End Using
            Catch e As Exception
                Console.WriteLine(e)
            End Try

            Console.WriteLine("Press any key to terminate...")
            Console.ReadKey()
        End Sub

        Private Shared Function ServePage(p As InterceptRequestParameters) As InterceptRequestResponse
            If p.UrlRequest.Url <> PageUrl Then
                Return InterceptRequestResponse.Proceed()
            End If

            Dim htmlBytes() As Byte = Encoding.UTF8.GetBytes("<html>
                                     <body>
                                        <script type='text/javascript'>
                                            var SetTitle = function ()
                                            {
                                                 document.title = window.external.GetTitle();
                                            };
                                        </script>
                                     </body>
                                   </html>")

            Dim options As New UrlRequestJobOptions With {
                .Headers = New List(Of HttpHeader) From {New HttpHeader("Content-Type", "text/html")}
            }
            Dim job As UrlRequestJob = p.Network.CreateUrlRequestJob(p.UrlRequest, options)
            job.Write(htmlBytes)
            job.Complete()
            Return InterceptRequestResponse.Intercept(job)
        End Function

        Public NotInheritable Class ObjectForScripting
            Public Function GetTitle() As String
                Return "Document title from .NET"
            End Function
        End Class
    End Class
End Namespace
