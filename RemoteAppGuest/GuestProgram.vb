Imports System.Drawing
Imports System.IO
Imports Microsoft.Win32

''' <summary>
''' RemoteApp Guest: runs in the VM, started by RemoteApp Tray as a RemoteApp, without a window
''' and without administrator rights. It writes a report into a folder of the host computer,
''' reached through the redirected drive (\\tsclient):
'''   inventory "folder"  - programs of the Start Menu with icons, and the state of the VM
'''   windows "folder"    - the application windows open in this session, and the state of the VM
''' It reads only; nothing on the VM is changed.
''' </summary>
Module GuestProgram

    Function Main(args As String()) As Integer
        Dim folder As String = Nothing
        Try
            Dim command = If(args.Length > 0, args(0).ToLowerInvariant(), "")
            folder = If(args.Length > 1, args(1), "")
            ' selftest: the same as inventory, into any folder; used by the automated tests
            Dim selfTest = (command = "selftest")
            If selfTest Then command = "inventory"
            If Not selfTest AndAlso Not GuestData.IsExchangeFolder(folder) Then Return 2
            If Not Directory.Exists(folder) Then Return 3

            Dim report As New GuestReport
            report.State = ReadState()
            Select Case command
                Case "inventory"
                    report.Apps = ReadStartMenu(folder)
                    report.Windows = ReadWindows()
                Case "windows"
                    report.Windows = ReadWindows()
                Case Else
                    Return 2
            End Select
            GuestData.Save(report, Path.Combine(folder, GuestData.ReportFileName))
            Return 0
        Catch ex As Exception
            Try
                If Not String.IsNullOrEmpty(folder) AndAlso Directory.Exists(folder) Then File.WriteAllText(Path.Combine(folder, GuestData.ErrorFileName), ex.ToString())
            Catch
            End Try
            Return 1
        End Try
    End Function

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

    Private Function ReadState() As GuestState
        Dim state As New GuestState
        state.MachineName = Environment.MachineName
        state.ToolVersion = Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString()
        Dim serviceDll = ReadRegistry("SYSTEM\CurrentControlSet\Services\TermService\Parameters", "ServiceDll", "")
        If serviceDll <> "" Then state.WrapperActive = If(serviceDll.Trim().ToLowerInvariant().EndsWith("\termsrv.dll"), "0", "1")
        state.HostOptionsLevel = ReadRegistry("SOFTWARE\RemoteApp Tool", "HostOptionsSaved", "0")
        state.RemoteAppLimitMs = ReadRegistry("SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services", "RemoteAppLogoffTimeLimit", "-1")
        Return state
    End Function

    ''' <summary>Shortcuts of the Start Menu, for all users and for the current user.</summary>
    Private Function ReadStartMenu(iconFolder As String) As List(Of GuestApp)
        Dim found As New List(Of GuestApp)
        Dim shell As Object = CreateObject("WScript.Shell")
        Dim windowsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
        For Each root In New String() {Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
                                       Environment.GetFolderPath(Environment.SpecialFolder.StartMenu)}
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
                Dim iconName = GuestData.SafeFileName(app.Name) & ".png"
                Using icon = Drawing.Icon.ExtractAssociatedIcon(app.Path)
                    Using bitmap = icon.ToBitmap()
                        bitmap.Save(Path.Combine(iconFolder, iconName), Imaging.ImageFormat.Png)
                    End Using
                End Using
                app.IconFile = iconName
            Catch
                app.IconFile = ""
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

    ' Processes of Windows itself that have a window in a remote session
    Private ReadOnly SystemProcesses As String() = {"rdpinit", "rdpshell", "dwm", "csrss", "winlogon", "textinputhost",
        "shellexperiencehost", "startmenuexperiencehost", "searchhost", "applicationframehost", "systemsettings", "ctfmon", "conhost"}

    ''' <summary>Processes of this session that have a main window with a title.</summary>
    Private Function ReadWindows() As List(Of String)
        Dim titles As New List(Of String)
        Dim own = Process.GetCurrentProcess()
        For Each p In Process.GetProcesses()
            Try
                If p.SessionId <> own.SessionId OrElse p.Id = own.Id Then Continue For
                If p.MainWindowHandle = IntPtr.Zero Then Continue For
                Dim title = p.MainWindowTitle
                If String.IsNullOrEmpty(title) Then Continue For
                If Array.IndexOf(SystemProcesses, p.ProcessName.ToLowerInvariant()) >= 0 Then Continue For
                titles.Add(title & " (" & p.ProcessName & ")")
            Catch
                ' A process that ended meanwhile, or without access
            End Try
        Next
        titles.Sort(StringComparer.CurrentCultureIgnoreCase)
        Return titles
    End Function

End Module
