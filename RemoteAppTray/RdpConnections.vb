Imports System.Runtime.InteropServices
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
    Public Const DisconnectAppName As String = "RemoteAppToolDisconnect"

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

    <StructLayout(LayoutKind.Sequential)>
    Private Structure MIB_TCPROW_OWNER_PID
        Public State As UInteger
        Public LocalAddr As UInteger
        Public LocalPort As UInteger
        Public RemoteAddr As UInteger
        Public RemotePort As UInteger
        Public OwningPid As UInteger
    End Structure

    Private Const AF_INET As Integer = 2
    Private Const TCP_TABLE_OWNER_PID_CONNECTIONS As Integer = 4
    Private Const MIB_TCP_STATE_ESTAB As UInteger = 5

    <DllImport("iphlpapi.dll", SetLastError:=True)>
    Private Function GetExtendedTcpTable(table As IntPtr, ByRef size As Integer, sort As Boolean, af As Integer, tableClass As Integer, reserved As Integer) As UInteger
    End Function

    ''' <summary>Remote IPv4 endpoints (address:port) of the established TCP connections of mstsc.exe.</summary>
    Private Function MstscEndpoints() As HashSet(Of String)
        Dim result As New HashSet(Of String)
        Dim pids As New HashSet(Of UInteger)
        For Each p In Process.GetProcessesByName("mstsc")
            pids.Add(CUInt(p.Id))
            p.Dispose()
        Next
        If pids.Count = 0 Then Return result

        Dim size = 0
        GetExtendedTcpTable(IntPtr.Zero, size, False, AF_INET, TCP_TABLE_OWNER_PID_CONNECTIONS, 0)
        Dim buffer = Marshal.AllocHGlobal(size)
        Try
            If GetExtendedTcpTable(buffer, size, False, AF_INET, TCP_TABLE_OWNER_PID_CONNECTIONS, 0) <> 0 Then Return result
            Dim count = Marshal.ReadInt32(buffer)
            Dim rowSize = Marshal.SizeOf(GetType(MIB_TCPROW_OWNER_PID))
            For i = 0 To count - 1
                Dim row = CType(Marshal.PtrToStructure(New IntPtr(buffer.ToInt64() + 4 + i * rowSize), GetType(MIB_TCPROW_OWNER_PID)), MIB_TCPROW_OWNER_PID)
                If row.State <> MIB_TCP_STATE_ESTAB OrElse Not pids.Contains(row.OwningPid) Then Continue For
                Dim ip = New Net.IPAddress(row.RemoteAddr).ToString()
                Dim port = ((row.RemotePort And &HFF) << 8) Or ((row.RemotePort >> 8) And &HFF)
                result.Add(ip & ":" & port)
            Next
        Finally
            Marshal.FreeHGlobal(buffer)
        End Try
        Return result
    End Function

    ''' <summary>
    ''' Hosts that have an open Remote Desktop connection from this computer.
    ''' mstsc can serve all connections from one process (mstsc.exe -Embedding), so the
    ''' host is found from the TCP connections of mstsc.exe, not from its command line.
    ''' </summary>
    Public Function ConnectedHosts(hosts As IEnumerable(Of String)) As HashSet(Of String)
        Dim result As New HashSet(Of String)
        Dim endpoints As HashSet(Of String)
        Try
            endpoints = MstscEndpoints()
        Catch
            Return result
        End Try
        If endpoints.Count = 0 Then Return result

        For Each host In hosts
            Dim name = host
            Dim port = 3389
            Dim colon = host.LastIndexOf(":"c)
            If colon > 0 AndAlso Integer.TryParse(host.Substring(colon + 1), port) Then name = host.Substring(0, colon)
            Try
                For Each address In Net.Dns.GetHostAddresses(name)
                    If address.AddressFamily = Net.Sockets.AddressFamily.InterNetwork AndAlso endpoints.Contains(address.ToString() & ":" & port) Then
                        result.Add(host)
                        Exit For
                    End If
                Next
            Catch
                ' Name that does not resolve: treated as not connected
            End Try
        Next
        Return result
    End Function

    Public Sub Launch(app As RdpApp)
        Process.Start(New ProcessStartInfo(MstscPath, """" & app.FilePath & """") With {.UseShellExecute = False})
    End Sub

    ''' <summary>Closes all Remote Desktop connections of this computer; the sessions on the VMs stay, disconnected.</summary>
    Public Sub DisconnectAll()
        For Each p In Process.GetProcessesByName("mstsc")
            Try
                p.Kill()
            Catch
            End Try
            p.Dispose()
        Next
    End Sub

    ''' <summary>
    ''' Disconnects the session on one host by starting the published tsdiscon.exe in it.
    ''' The apps keep running in the VM. Needs "RemoteApp Tray entries" in Host Options on the VM.
    ''' </summary>
    Public Sub Disconnect(host As String, userName As String)
        StartHelper(host, userName, DisconnectAppName, "Disconnect")
    End Sub

    ''' <summary>
    ''' Ends the user's session on the host by starting the published logoff.exe in it.
    ''' Needs "RemoteApp Tray entries" in Host Options on the VM.
    ''' </summary>
    Public Sub Logoff(host As String, userName As String)
        StartHelper(host, userName, LogoffAppName, "Log off")
    End Sub

    Private Sub StartHelper(host As String, userName As String, appName As String, title As String)
        Dim file = TempRdpPath(title, host)
        Dim lines As New List(Of String) From {
            "full address:s:" & host,
            "remoteapplicationmode:i:1",
            "remoteapplicationprogram:s:||" & appName,
            "remoteapplicationname:s:" & title,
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
