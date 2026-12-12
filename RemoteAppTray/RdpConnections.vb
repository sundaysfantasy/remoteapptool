Imports System.Management
Imports System.Text.RegularExpressions

''' <summary>A RemoteApp connection file (.rdp) from the apps folder.</summary>
Public Class RdpApp
    Public FilePath As String
    Public Name As String
    Public Host As String
    Public UserName As String
    Public AlwaysPrompts As Boolean
End Class

''' <summary>
''' Reads .rdp files, finds the running Remote Desktop connections (mstsc.exe)
''' and starts, disconnects or logs off sessions.
''' </summary>
Module RdpConnections

    ' Name of the RemoteApp that RemoteApp Tool publishes on the VM for "Log off" (Host Options)
    Public Const LogoffAppName As String = "RemoteAppToolLogoff"
    Public Const ExplorerAppName As String = "RemoteAppToolExplorer"

    Public ReadOnly Property MstscPath As String
        Get
            Return Path.Combine(Environment.SystemDirectory, "mstsc.exe")
        End Get
    End Property

    Public Function NormalizeHost(address As String) As String
        Dim h = address.Trim().ToLowerInvariant()
        If h.EndsWith(":3389") Then h = h.Substring(0, h.Length - 5)
        Return h
    End Function

    Private Function ReadRdpLines(filePath As String) As String()
        Try
            Return File.ReadAllLines(filePath) ' detects UTF-8/UTF-16 from the BOM
        Catch
            Return New String() {}
        End Try
    End Function

    Private Function RdpValue(lines As String(), name As String) As String
        Dim prefix = name.ToLowerInvariant() & ":"
        For Each line In lines
            Dim l = line.Trim()
            If l.ToLowerInvariant().StartsWith(prefix) Then
                Dim parts = l.Split(New Char() {":"c}, 3)
                If parts.Length = 3 Then Return parts(2).Trim()
            End If
        Next
        Return Nothing
    End Function

    Public Function ReadApp(filePath As String) As RdpApp
        Dim lines = ReadRdpLines(filePath)
        Dim address = RdpValue(lines, "full address")
        If String.IsNullOrEmpty(address) Then Return Nothing
        Dim app As New RdpApp With {
            .FilePath = filePath,
            .Host = NormalizeHost(address),
            .Name = RdpValue(lines, "remoteapplicationname"),
            .UserName = RdpValue(lines, "username"),
            .AlwaysPrompts = (RdpValue(lines, "prompt for credentials") = "1")
        }
        If String.IsNullOrEmpty(app.Name) Then app.Name = Path.GetFileNameWithoutExtension(filePath)
        Return app
    End Function

    Public Function LoadApps() As List(Of RdpApp)
        Dim result As New List(Of RdpApp)
        Dim folder = AppsFolder
        Try
            Directory.CreateDirectory(folder)
            For Each f In Directory.GetFiles(folder, "*.rdp")
                Dim app = ReadApp(f)
                If app IsNot Nothing Then result.Add(app)
            Next
        Catch
        End Try
        Return result.OrderBy(Function(a) a.Name, StringComparer.CurrentCultureIgnoreCase).ToList()
    End Function

    ''' <summary>Running mstsc.exe processes, grouped by the host they are connected to.</summary>
    Public Function RunningConnections() As Dictionary(Of String, List(Of Integer))
        Dim result As New Dictionary(Of String, List(Of Integer))
        Try
            Using searcher As New ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = 'mstsc.exe'")
                For Each p As ManagementObject In searcher.Get()
                    Dim pid = Convert.ToInt32(p("ProcessId"))
                    Dim host = HostFromCommandLine(TryCast(p("CommandLine"), String))
                    If host Is Nothing Then host = "?"
                    If Not result.ContainsKey(host) Then result(host) = New List(Of Integer)
                    result(host).Add(pid)
                Next
            End Using
        Catch
        End Try
        Return result
    End Function

    Private Function HostFromCommandLine(commandLine As String) As String
        If String.IsNullOrEmpty(commandLine) Then Return Nothing
        Dim v = Regex.Match(commandLine, "/v:\s*""?([^\s""]+)", RegexOptions.IgnoreCase)
        If v.Success Then Return NormalizeHost(v.Groups(1).Value)
        Dim rdp = Regex.Match(commandLine, """([^""]+\.rdp)""|(\S+\.rdp)", RegexOptions.IgnoreCase)
        If rdp.Success Then
            Dim file = If(rdp.Groups(1).Success, rdp.Groups(1).Value, rdp.Groups(2).Value)
            Dim app = ReadApp(file)
            If app IsNot Nothing Then Return app.Host
        End If
        Return Nothing
    End Function

    Public Sub Launch(app As RdpApp)
        Process.Start(New ProcessStartInfo(MstscPath, """" & app.FilePath & """") With {.UseShellExecute = False})
    End Sub

    ''' <summary>Closes the local connection; the session on the VM stays, disconnected.</summary>
    Public Sub Disconnect(pids As IEnumerable(Of Integer))
        For Each pid In pids
            Try
                Using p = Process.GetProcessById(pid)
                    p.Kill()
                End Using
            Catch
            End Try
        Next
    End Sub

    Private Function TempRdpPath(prefix As String, host As String) As String
        Dim folder = Path.Combine(Path.GetTempPath(), "RemoteApp Tray")
        Directory.CreateDirectory(folder)
        Return Path.Combine(folder, prefix & " " & Regex.Replace(host, "[^\w\.-]", "_") & ".rdp")
    End Function

    ''' <summary>
    ''' Settings of an existing .rdp file for the host without the RemoteApp lines,
    ''' so the extra connections keep its redirections and display options.
    ''' </summary>
    Private Function BaseLines(host As String, template As RdpApp) As List(Of String)
        Dim lines As New List(Of String)
        If template IsNot Nothing Then
            For Each line In ReadRdpLines(template.FilePath)
                Dim l = line.Trim().ToLowerInvariant()
                If l = "" OrElse l.StartsWith("remoteapplication") OrElse l.StartsWith("signature:") OrElse l.StartsWith("signscope:") _
                   OrElse l.StartsWith("prompt for credentials:") OrElse l.StartsWith("screen mode id:") Then Continue For
                lines.Add(line.Trim())
            Next
        End If
        If Not lines.Any(Function(x) x.ToLowerInvariant().StartsWith("full address:")) Then lines.Insert(0, "full address:s:" & host)
        lines.Add("prompt for credentials:i:0")
        Return lines
    End Function

    ''' <summary>File Explorer of the VM as a RemoteApp (needs "RemoteApp Tray entries" in Host Options).</summary>
    Public Sub LaunchExplorer(host As String, template As RdpApp)
        Dim lines = BaseLines(host, template)
        lines.Add("remoteapplicationmode:i:1")
        lines.Add("remoteapplicationprogram:s:||" & ExplorerAppName)
        lines.Add("remoteapplicationname:s:File Explorer")
        If Not lines.Any(Function(x) x.ToLowerInvariant().StartsWith("disableremoteappcapscheck:")) Then lines.Add("disableremoteappcapscheck:i:1")
        StartRdp(TempRdpPath("File Explorer", host), lines)
    End Sub

    ''' <summary>
    ''' Full desktop of the VM in a window (70% of the screen). The remote resolution
    ''' follows the window size when it is resized (dynamic resolution).
    ''' </summary>
    Public Sub LaunchDesktop(host As String, template As RdpApp)
        Dim lines = BaseLines(host, template).Where(Function(x)
                                                        Dim l = x.ToLowerInvariant()
                                                        Return Not (l.StartsWith("dynamic resolution:") OrElse l.StartsWith("smart sizing:") OrElse
                                                                    l.StartsWith("use multimon:") OrElse l.StartsWith("desktopwidth:") OrElse
                                                                    l.StartsWith("desktopheight:") OrElse l.StartsWith("winposstr:"))
                                                    End Function).ToList()
        Dim area = Screen.PrimaryScreen.WorkingArea
        lines.Add("screen mode id:i:1")
        lines.Add("use multimon:i:0")
        lines.Add("dynamic resolution:i:1")
        lines.Add("smart sizing:i:0")
        lines.Add("desktopwidth:i:" & (area.Width * 7 \ 10))
        lines.Add("desktopheight:i:" & (area.Height * 7 \ 10))
        StartRdp(TempRdpPath("Desktop", host), lines)
    End Sub

    Private Sub StartRdp(file As String, lines As List(Of String))
        IO.File.WriteAllLines(file, lines.ToArray(), Text.Encoding.Unicode)
        Process.Start(New ProcessStartInfo(MstscPath, """" & file & """") With {.UseShellExecute = False})
    End Sub

    ''' <summary>
    ''' Ends the user's session on the host by starting the published logoff.exe in it.
    ''' Needs "Allow log off from RemoteApp Tray" in Host Options on the VM.
    ''' </summary>
    Public Sub Logoff(host As String, userName As String)
        Dim file = TempRdpPath("Log off", host)
        Dim lines As New List(Of String) From {
            "full address:s:" & host,
            "remoteapplicationmode:i:1",
            "remoteapplicationprogram:s:||" & LogoffAppName,
            "remoteapplicationname:s:Log off",
            "disableremoteappcapscheck:i:1",
            "prompt for credentials:i:0",
            "redirectclipboard:i:0",
            "redirectprinters:i:0",
            "redirectsmartcards:i:0",
            "redirectwebauthn:i:0",
            "audiomode:i:2"
        }
        If Not String.IsNullOrEmpty(userName) Then lines.Add("username:s:" & userName)
        IO.File.WriteAllLines(file, lines.ToArray(), Text.Encoding.Unicode)
        Process.Start(New ProcessStartInfo(MstscPath, """" & file & """") With {.UseShellExecute = False})
    End Sub

End Module
