Imports System.Drawing
Imports System.IO
Imports System.Net
Imports System.Net.Security
Imports System.Net.Sockets
Imports System.Runtime.InteropServices
Imports System.Security.Principal
Imports System.Threading
Imports Microsoft.Win32

''' <summary>
''' RemoteApp Guest: a Windows service in the VM. RemoteApp Tray on the host connects to it,
''' signs in with a Windows account of the VM and asks for a report:
'''   state      - settings of the VM and the sessions of that account with their programs
'''   inventory  - the same, and the programs of the Start Menu with their icons
''' It only reads; nothing on the VM is changed and nothing received is used as a path or a command.
''' Started as:  "RemoteApp Guest.exe" service          by the Service Control Manager
'''              "RemoteApp Guest.exe" selftest folder  by the automated tests
''' </summary>
Module GuestProgram

    Function Main(args As String()) As Integer
        Dim command = If(args.Length > 0, args(0).ToLowerInvariant(), "")
        Select Case command
            Case "service"
                ServiceProcess.ServiceBase.Run(New GuestService())
                Return 0
            Case "selftest"
                ' The report for the current user, written into a folder
                Try
                    Dim folder = If(args.Length > 1, args(1), "")
                    If Not Directory.Exists(folder) Then Return 3
                    Dim report = GuestReader.Read(WindowsIdentity.GetCurrent(), True)
                    GuestData.SaveToFolder(report, folder)
                    Return 0
                Catch ex As Exception
                    Try
                        File.WriteAllText(Path.Combine(args(1), "error.txt"), ex.ToString())
                    Catch
                    End Try
                    Return 1
                End Try
            Case Else
                Return 2
        End Select
    End Function

End Module

Public Class GuestService
    Inherits ServiceProcess.ServiceBase

    Private Server As GuestServer

    Public Sub New()
        ServiceName = GuestData.ServiceName
        CanStop = True
        CanShutdown = True
        AutoLog = True
    End Sub

    Protected Overrides Sub OnStart(args As String())
        Server = New GuestServer()
        Server.Start(GuestReader.ConfiguredPort())
    End Sub

    Protected Overrides Sub OnStop()
        If Server IsNot Nothing Then Server.Stop()
        Server = Nothing
    End Sub

    Protected Overrides Sub OnShutdown()
        OnStop()
    End Sub

End Class

''' <summary>Listens for RemoteApp Tray and answers one request per connection.</summary>
Public Class GuestServer

    Private ReadOnly Listeners As New List(Of TcpListener)
    ' At most this many requests are worked on at once; the others are closed at once
    Private ReadOnly Slots As New Semaphore(4, 4)
    Private Stopping As Boolean
    Private Const TimeoutMs As Integer = 15000

    Public Sub Start(port As Integer)
        ' IPv4 must work; IPv6 is added when the computer has it (an IPv6 listener of Windows takes IPv6 only)
        Dim v4 As New TcpListener(IPAddress.Any, port)
        v4.Start()
        Listeners.Add(v4)
        If Socket.OSSupportsIPv6 Then
            Try
                Dim v6 As New TcpListener(IPAddress.IPv6Any, port)
                v6.Start()
                Listeners.Add(v6)
            Catch
            End Try
        End If
        For Each listener In Listeners
            Dim l = listener
            Dim worker As New Thread(Sub() AcceptLoop(l)) With {.IsBackground = True, .Name = "RemoteApp Guest listener"}
            worker.Start()
        Next
    End Sub

    Public Sub [Stop]()
        Stopping = True
        For Each listener In Listeners
            Try
                listener.Stop()
            Catch
            End Try
        Next
        Listeners.Clear()
    End Sub

    Private Sub AcceptLoop(listener As TcpListener)
        While Not Stopping
            Dim client As TcpClient
            Try
                client = listener.AcceptTcpClient()
            Catch
                ' The listener was stopped, or the connection was dropped before it was taken
                If Stopping Then Return
                Thread.Sleep(200)
                Continue While
            End Try
            If Not Slots.WaitOne(0) Then
                client.Close()
                Continue While
            End If
            Dim c = client
            ThreadPool.QueueUserWorkItem(Sub(state)
                                             Try
                                                 Serve(c)
                                             Catch
                                                 ' A request that fails is closed; the service goes on
                                             Finally
                                                 Try
                                                     c.Close()
                                                 Catch
                                                 End Try
                                                 Slots.Release()
                                             End Try
                                         End Sub)
        End While
    End Sub

    Private Sub Serve(client As TcpClient)
        client.ReceiveTimeout = TimeoutMs
        client.SendTimeout = TimeoutMs
        Using secure As New NegotiateStream(client.GetStream(), False)
            ' The account of the VM is checked by Windows itself; encryption and signing are required
            secure.AuthenticateAsServer()
            If Not secure.IsAuthenticated OrElse Not secure.IsEncrypted OrElse Not secure.IsSigned Then Return
            Dim identity = TryCast(secure.RemoteIdentity, WindowsIdentity)
            If identity Is Nothing OrElse Not identity.IsAuthenticated OrElse identity.IsAnonymous OrElse identity.IsGuest Then Return

            Dim command = System.Text.Encoding.ASCII.GetString(GuestData.ReadFrame(secure, GuestData.MaxCommandBytes))
            Dim report As GuestReport
            Select Case command
                Case GuestData.CommandState
                    report = GuestReader.Read(identity, False)
                Case GuestData.CommandInventory
                    report = GuestReader.Read(identity, True)
                Case Else
                    Return
            End Select
            Using memory As New MemoryStream()
                GuestData.ToXml(report).Save(memory)
                GuestData.WriteFrame(secure, memory.ToArray())
            End Using
        End Using
    End Sub

End Class

''' <summary>Reads what a report contains from the VM.</summary>
Module GuestReader

    Private Const ToolKey As String = "SOFTWARE\RemoteApp Tool"

    Private Function ReadRegistry(keyPath As String, valueName As String, missing As String) As String
        Try
            Using key = Registry.LocalMachine.OpenSubKey(keyPath, False)
                If key Is Nothing Then Return missing
                Dim value = key.GetValue(valueName, Nothing, RegistryValueOptions.DoNotExpandEnvironmentNames)
                Return If(value Is Nothing, missing, Convert.ToString(value))
            End Using
        Catch
            Return ""
        End Try
    End Function

    ''' <summary>The port the service listens on: GuestPort under the key of RemoteApp Tool, or the default.</summary>
    Public Function ConfiguredPort() As Integer
        Dim port As Integer
        If Integer.TryParse(ReadRegistry(ToolKey, "GuestPort", ""), port) AndAlso port > 0 AndAlso port < 65536 Then Return port
        Return GuestData.DefaultPort
    End Function

    Public Function Read(user As WindowsIdentity, withApps As Boolean) As GuestReport
        Dim report As New GuestReport
        report.State = ReadState()
        report.Sessions = ReadSessions(user.Name)
        If withApps Then report.Apps = ReadStartMenu(user)
        Return report
    End Function

    Private Function ReadState() As GuestState
        Dim state As New GuestState
        state.MachineName = Environment.MachineName
        state.ToolVersion = Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString()
        Dim serviceDll = ReadRegistry("SYSTEM\CurrentControlSet\Services\TermService\Parameters", "ServiceDll", "")
        If serviceDll <> "" Then state.WrapperActive = If(serviceDll.Trim().ToLowerInvariant().EndsWith("\termsrv.dll"), "0", "1")
        state.HostOptionsLevel = ReadRegistry(ToolKey, "HostOptionsSaved", "0")
        state.RemoteAppLimitMs = ReadRegistry("SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services", "RemoteAppLogoffTimeLimit", "-1")
        state.AllowAnyProgram = If(ReadRegistry("SOFTWARE\Microsoft\Windows NT\CurrentVersion\Terminal Server\TSAppAllowList", "fDisabledAllowList", "0") = "1", "1", "0")
        Return state
    End Function

#Region "Sessions"

    <StructLayout(LayoutKind.Sequential)>
    Private Structure WTS_SESSION_INFO
        Public SessionId As Integer
        Public WinStationName As IntPtr
        Public State As Integer
    End Structure

    <DllImport("wtsapi32.dll", SetLastError:=True)>
    Private Function WTSEnumerateSessionsW(server As IntPtr, reserved As Integer, version As Integer, ByRef sessions As IntPtr, ByRef count As Integer) As Boolean
    End Function

    <DllImport("wtsapi32.dll", SetLastError:=True)>
    Private Function WTSQuerySessionInformationW(server As IntPtr, sessionId As Integer, infoClass As Integer, ByRef buffer As IntPtr, ByRef bytes As Integer) As Boolean
    End Function

    <DllImport("wtsapi32.dll")>
    Private Sub WTSFreeMemory(memory As IntPtr)
    End Sub

    <DllImport("kernel32.dll")>
    Private Function WTSGetActiveConsoleSessionId() As Integer
    End Function

    Private Const WTSUserName As Integer = 5
    Private Const WTSDomainName As Integer = 7

    Private Function SessionText(sessionId As Integer, infoClass As Integer) As String
        Dim buffer As IntPtr
        Dim bytes As Integer
        If Not WTSQuerySessionInformationW(IntPtr.Zero, sessionId, infoClass, buffer, bytes) Then Return ""
        Try
            Return If(Marshal.PtrToStringUni(buffer), "")
        Finally
            WTSFreeMemory(buffer)
        End Try
    End Function

    ''' <summary>The sessions of one account, with the programs that run in each.</summary>
    Private Function ReadSessions(account As String) As List(Of GuestSession)
        Dim result As New List(Of GuestSession)
        Try
            Dim list As IntPtr
            Dim count As Integer
            If Not WTSEnumerateSessionsW(IntPtr.Zero, 0, 1, list, count) Then Return result
            Dim processes = Process.GetProcesses()
            Try
                Dim console = WTSGetActiveConsoleSessionId()
                Dim size = Marshal.SizeOf(GetType(WTS_SESSION_INFO))
                For i = 0 To count - 1
                    Dim info = CType(Marshal.PtrToStructure(New IntPtr(list.ToInt64() + i * size), GetType(WTS_SESSION_INFO)), WTS_SESSION_INFO)
                    Dim user = SessionText(info.SessionId, WTSUserName)
                    If user = "" Then Continue For
                    Dim domain = SessionText(info.SessionId, WTSDomainName)
                    If Not GuestData.SameAccount(If(domain = "", user, domain & "\" & user), account, Environment.MachineName) Then Continue For
                    Dim session As New GuestSession With {
                        .Id = info.SessionId,
                        .IsConsole = (info.SessionId = console),
                        .State = If(info.State = 0, "active", If(info.State = 4, "disconnected", "other"))}
                    Dim names As New List(Of String)
                    For Each p In processes
                        Try
                            If p.SessionId = info.SessionId Then names.Add(p.ProcessName)
                        Catch
                            ' A process that ended meanwhile
                        End Try
                    Next
                    session.Programs = GuestData.ListPrograms(names)
                    result.Add(session)
                Next
            Finally
                WTSFreeMemory(list)
            End Try
        Catch
            ' Without the list of sessions the rest of the report is still of use
        End Try
        Return result
    End Function

#End Region

#Region "Start Menu"

    ''' <summary>The Start Menu folder of an account, from its profile folder; empty when it has none on this computer.</summary>
    Private Function UserStartMenu(user As WindowsIdentity) As String
        Try
            If user.User Is Nothing Then Return ""
            If user.User.Equals(WindowsIdentity.GetCurrent().User) Then Return Environment.GetFolderPath(Environment.SpecialFolder.StartMenu)
            Dim profile = ReadRegistry("SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" & user.User.Value, "ProfileImagePath", "")
            If profile = "" Then Return ""
            Return Path.Combine(Environment.ExpandEnvironmentVariables(profile), "AppData\Roaming\Microsoft\Windows\Start Menu")
        Catch
            Return ""
        End Try
    End Function

    ''' <summary>Shortcuts of the Start Menu, for all users and for the asking user.</summary>
    Private Function ReadStartMenu(user As WindowsIdentity) As List(Of GuestApp)
        Dim found As New List(Of GuestApp)
        Dim shell As Object = CreateObject("WScript.Shell")
        Dim windowsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
        For Each root In New String() {Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), UserStartMenu(user)}
            If String.IsNullOrEmpty(root) OrElse Not Directory.Exists(root) Then Continue For
            For Each linkFile In ShortcutFiles(root)
                Try
                    Dim link As Object = shell.CreateShortcut(linkFile)
                    Dim target = Environment.ExpandEnvironmentVariables(Convert.ToString(link.TargetPath))
                    Dim name = Path.GetFileNameWithoutExtension(linkFile)
                    If Not GuestData.IsWantedShortcut(name, target, File.Exists(target), windowsFolder) Then Continue For
                    found.Add(New GuestApp With {
                        .Name = name,
                        .Path = target,
                        .Arguments = Convert.ToString(link.Arguments),
                        .WorkingDirectory = Environment.ExpandEnvironmentVariables(Convert.ToString(link.WorkingDirectory))})
                Catch
                    ' A shortcut that cannot be read is left out
                End Try
            Next
        Next

        Dim apps = GuestData.Tidy(found)
        For Each app In apps
            Try
                Using icon = Drawing.Icon.ExtractAssociatedIcon(app.Path)
                    Using bitmap = icon.ToBitmap()
                        Using memory As New MemoryStream()
                            bitmap.Save(memory, Imaging.ImageFormat.Png)
                            app.IconPng = memory.ToArray()
                        End Using
                    End Using
                End Using
            Catch
                app.IconPng = Nothing
            End Try
        Next
        Return apps
    End Function

    Private Function ShortcutFiles(root As String) As List(Of String)
        Dim files As New List(Of String)
        Dim pending As New Stack(Of String)
        pending.Push(root)
        While pending.Count > 0
            Dim folder = pending.Pop()
            Try
                files.AddRange(Directory.GetFiles(folder, "*.lnk"))
                For Each child In Directory.GetDirectories(folder)
                    pending.Push(child)
                Next
            Catch
                ' A folder without access is skipped
            End Try
        End While
        Return files
    End Function

#End Region

End Module
