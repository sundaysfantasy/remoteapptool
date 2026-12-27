Imports System.Text.RegularExpressions

''' <summary>A RemoteApp connection file (.rdp) from the apps folder.</summary>
Public Class RdpApp
    Public FilePath As String
    Public Name As String
    Public Host As String
    Public UserName As String
    Public AlwaysPrompts As Boolean
    Public Port As Integer = RdpBuilder.DefaultPort
End Class

''' <summary>
''' Reads .rdp files and starts the connections: apps, File Explorer and full desktop.
''' </summary>
Module RdpConnections

    ' Name of the RemoteApp that RemoteApp Tool publishes on the VM for File Explorer (Host Options)
    Public Const ExplorerAppName As String = "RemoteAppToolExplorer"
    ' Name of the RemoteApp that RemoteApp Tool publishes on the VM for "Close session" (logoff.exe)
    Public Const LogoffAppName As String = "RemoteAppToolLogoff"

    Public ReadOnly Property MstscPath As String
        Get
            Return Path.Combine(Environment.SystemDirectory, "mstsc.exe")
        End Get
    End Property

    ''' <summary>The address without its port, lower case: the name a VM is known by.</summary>
    Public Function NormalizeHost(address As String) As String
        Dim host As String = Nothing
        Dim port As Integer
        RdpBuilder.SplitAddress(address, host, port)
        Return host.ToLowerInvariant()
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
        ' The port is in the address ("vm:3390") or on its own line
        Dim hostPart As String = Nothing
        RdpBuilder.SplitAddress(address, hostPart, app.Port)
        Dim portLine As Integer
        If Integer.TryParse(RdpValue(lines, "server port"), portLine) AndAlso portLine > 0 Then app.Port = portLine
        Return app
    End Function

    ''' <summary>Why the apps folder could not be read by the last LoadApps; empty when it was read.</summary>
    Public LoadAppsError As String = ""

    Public Function LoadApps() As List(Of RdpApp)
        Dim result As New List(Of RdpApp)
        Dim folder = AppsFolder
        LoadAppsError = ""
        Try
            Directory.CreateDirectory(folder)
            ' Files put there by hand, and one folder per VM with the files written by RemoteApp Tray
            Dim files As New List(Of String)(Directory.GetFiles(folder, "*.rdp"))
            For Each child In Directory.GetDirectories(folder)
                files.AddRange(Directory.GetFiles(child, "*.rdp"))
            Next
            For Each f In files
                Dim app = ReadApp(f)
                If app IsNot Nothing Then result.Add(app)
            Next
        Catch ex As Exception
            LoadAppsError = ex.Message
        End Try
        Return result.OrderBy(Function(a) a.Name, StringComparer.CurrentCultureIgnoreCase).ToList()
    End Function

    Public Sub Launch(app As RdpApp)
        Process.Start(New ProcessStartInfo(MstscPath, """" & app.FilePath & """") With {.UseShellExecute = False})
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
        If template Is Nothing Then
            ' A VM added in RemoteApp Tray: its own port and options
            Dim vm = VmStore.FindOrDefault(host)
            lines = RdpBuilder.BaseLines(vm.Host, vm.Port, RdpOptionsStore.Parse(vm.Options))
            lines.RemoveAll(Function(x) x.ToLowerInvariant().StartsWith("prompt for credentials:"))
        Else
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
    ''' Logs off the remote session of the user on the VM: runs logoff.exe as a RemoteApp, in the
    ''' session the connection lands in (needs "RemoteApp Tray entries" in Host Options).
    ''' </summary>
    Public Sub LaunchLogoff(host As String, template As RdpApp)
        Dim lines = BaseLines(host, template)
        lines.Add("remoteapplicationmode:i:1")
        lines.Add("remoteapplicationprogram:s:||" & LogoffAppName)
        lines.Add("remoteapplicationname:s:Close session")
        If Not lines.Any(Function(x) x.ToLowerInvariant().StartsWith("disableremoteappcapscheck:")) Then lines.Add("disableremoteappcapscheck:i:1")
        StartRdp(TempRdpPath("Close session", host), lines)
    End Sub

    ''' <summary>
    ''' The .rdp file used as the pattern for File Explorer, Full desktop, Close session and
    ''' RemoteApp Guest: none for a VM added in RemoteApp Tray (its stored options are used),
    ''' otherwise the first .rdp file of that VM.
    ''' </summary>
    Public Function TemplateFor(host As String, apps As IEnumerable(Of RdpApp)) As RdpApp
        If VmStore.Find(host) IsNot Nothing Then Return Nothing
        Return apps.FirstOrDefault(Function(a) a.Host = host)
    End Function

    ''' <summary>Starts RemoteApp Guest in the VM; it writes its report into the given folder of this computer.</summary>
    Public Sub LaunchGuest(host As String, template As RdpApp, command As String, tsClientFolder As String)
        StartRdp(TempRdpPath("Guest", host), RdpBuilder.GuestLines(BaseLines(host, template), command, tsClientFolder))
    End Sub

    ''' <summary>Writes the .rdp file of a program of the VM, with its icon next to it. Returns the path.</summary>
    Public Function WriteAppFile(vm As VmInfo, app As GuestApp, iconSourceFolder As String) As String
        Dim folder = VmStore.VmFolder(vm.Host)
        Directory.CreateDirectory(folder)
        Dim baseName = Path.Combine(folder, GuestData.SafeFileName(app.Name))
        Dim lines = RdpBuilder.AppLines(vm.Host, vm.Port, app, RdpOptionsStore.Parse(vm.Options))
        IO.File.WriteAllLines(baseName & ".rdp", lines.ToArray(), Text.Encoding.Unicode)
        Try
            If app.IconFile <> "" AndAlso iconSourceFolder IsNot Nothing Then
                Dim source = Path.Combine(iconSourceFolder, app.IconFile)
                If IO.File.Exists(source) AndAlso Not String.Equals(source, baseName & ".png", StringComparison.OrdinalIgnoreCase) Then IO.File.Copy(source, baseName & ".png", True)
            End If
        Catch
        End Try
        Return baseName & ".rdp"
    End Function

    Private ReadOnly IconCache As New Dictionary(Of String, Image)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>The picture next to an .rdp file (same name, .png or .ico); Nothing when there is none.</summary>
    Public Function AppImage(rdpFile As String) As Image
        Try
            Dim baseName = Path.Combine(Path.GetDirectoryName(rdpFile), Path.GetFileNameWithoutExtension(rdpFile))
            For Each extension In New String() {".png", ".ico"}
                Dim file = baseName & extension
                If Not IO.File.Exists(file) Then Continue For
                Dim key = file & "|" & IO.File.GetLastWriteTimeUtc(file).Ticks
                Dim cached As Image = Nothing
                If IconCache.TryGetValue(key, cached) Then Return cached
                Dim picture As Image
                If extension = ".ico" Then
                    Using icon As New Icon(file, 32, 32)
                        picture = icon.ToBitmap()
                    End Using
                Else
                    ' Read through memory, so the file is not kept open
                    Using stream As New MemoryStream(IO.File.ReadAllBytes(file))
                        Using loaded = Image.FromStream(stream)
                            picture = New Bitmap(loaded)
                        End Using
                    End Using
                End If
                IconCache(key) = picture
                Return picture
            Next
        Catch
        End Try
        Return Nothing
    End Function

    ''' <summary>Full desktop of the VM, full screen.</summary>
    Public Sub LaunchDesktop(host As String, template As RdpApp)
        ' rdpinit.exe as shell is for RemoteApp only; a full desktop needs the normal shell
        Dim lines = BaseLines(host, template).Where(Function(x) Not x.ToLowerInvariant().StartsWith("alternate shell:")).ToList()
        lines.Add("screen mode id:i:2")
        StartRdp(TempRdpPath("Desktop", host), lines)
    End Sub

    Private Sub StartRdp(file As String, lines As List(Of String))
        IO.File.WriteAllLines(file, lines.ToArray(), Text.Encoding.Unicode)
        Process.Start(New ProcessStartInfo(MstscPath, """" & file & """") With {.UseShellExecute = False})
    End Sub


End Module
