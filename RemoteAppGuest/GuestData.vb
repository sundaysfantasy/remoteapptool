Imports System.IO
Imports System.Net
Imports System.Net.Security
Imports System.Net.Sockets
Imports System.Security.Principal
Imports System.Xml.Linq

''' <summary>An application found in the Start Menu of the VM.</summary>
Public Class GuestApp
    Public Name As String = ""
    Public Path As String = ""
    Public Arguments As String = ""
    Public WorkingDirectory As String = ""
    ''' <summary>File name of the icon (PNG) next to a saved report; empty when there is none.</summary>
    Public IconFile As String = ""
    ''' <summary>The icon as PNG, while the report travels from the VM; Nothing when there is none.</summary>
    Public IconPng As Byte()
End Class

''' <summary>A session of the asking user on the VM.</summary>
Public Class GuestSession
    Public Id As Integer
    ''' <summary>"active", "disconnected" or "other".</summary>
    Public State As String = ""
    ''' <summary>True for the session of the physical (VMware) console.</summary>
    Public IsConsole As Boolean
    ''' <summary>Programs running in the session, without the ones that belong to Windows.</summary>
    Public Programs As New List(Of String)
End Class

''' <summary>What RemoteApp Guest reports about the VM. Text values are empty when they could not be read.</summary>
Public Class GuestState
    Public MachineName As String = ""
    ''' <summary>Version of the RemoteApp Guest service, the same as the RemoteApp Tool it came with.</summary>
    Public ToolVersion As String = ""
    ''' <summary>"1" when the Remote Desktop service uses the RDP wrapper, "0" when not.</summary>
    Public WrapperActive As String = ""
    ''' <summary>Value of HostOptionsSaved; "0" when the settings were never applied.</summary>
    Public HostOptionsLevel As String = ""
    ''' <summary>RemoteAppLogoffTimeLimit in milliseconds; "-1" when not configured.</summary>
    Public RemoteAppLimitMs As String = ""
    ''' <summary>"1" when programs that are not published may be started as RemoteApps, "0" when not.</summary>
    Public AllowAnyProgram As String = ""
End Class

Public Class GuestReport
    Public State As New GuestState
    Public Apps As New List(Of GuestApp)
    Public Sessions As New List(Of GuestSession)
End Class

''' <summary>Why RemoteApp Guest gave no report.</summary>
Public Enum GuestProblem
    None
    ''' <summary>Nothing answers on the port: service not installed, stopped, or blocked by the firewall.</summary>
    Unreachable
    ''' <summary>The VM did not accept the user name and password.</summary>
    Refused
    ''' <summary>Connected and signed in, but the answer was not a report.</summary>
    BadAnswer
End Enum

Public Class GuestException
    Inherits Exception
    Public ReadOnly Problem As GuestProblem
    Public Sub New(problem As GuestProblem, message As String)
        MyBase.New(message)
        Me.Problem = problem
    End Sub
End Class

''' <summary>
''' The report of RemoteApp Guest (a service in the VM) and the way RemoteApp Tray (on the host)
''' asks for it: a TCP connection, signed in with a Windows account of the VM, encrypted and signed.
''' </summary>
Public Module GuestData

    Public Const ReportFileName As String = "report.xml"
    Public Const GuestExeName As String = "RemoteApp Guest.exe"
    ''' <summary>Entry of 6.7.0.0, when RemoteApp Guest was started as a RemoteApp; removed on save.</summary>
    Public Const GuestAppName As String = "RemoteAppToolGuest"
    Public Const ServiceName As String = "RemoteAppGuest"
    Public Const DefaultPort As Integer = 47631
    Public Const CommandState As String = "state"
    Public Const CommandInventory As String = "inventory"
    ''' <summary>Largest answer accepted from a VM (a few hundred icons are well below it).</summary>
    Public Const MaxAnswerBytes As Integer = 32 * 1024 * 1024
    Public Const MaxCommandBytes As Integer = 64

    ''' <summary>A name usable as a file name, without the characters Windows does not allow.</summary>
    Public Function SafeFileName(name As String) As String
        If name Is Nothing Then name = ""
        Dim result As New System.Text.StringBuilder
        For Each c In name.Trim()
            If Array.IndexOf(IO.Path.GetInvalidFileNameChars(), c) >= 0 OrElse c = "\"c OrElse c = "/"c OrElse c = ":"c Then
                result.Append("_"c)
            Else
                result.Append(c)
            End If
        Next
        Dim text = result.ToString().Trim().TrimEnd("."c)
        If text = "" Then text = "app"
        If text.Length > 80 Then text = text.Substring(0, 80).Trim()
        Return text
    End Function

    ''' <summary>
    ''' True for a shortcut worth listing: its target is an existing .exe, outside the Windows
    ''' Installer cache (the target of an advertised MSI shortcut), and it is not an uninstaller.
    ''' </summary>
    Public Function IsWantedShortcut(name As String, target As String, targetExists As Boolean, windowsFolder As String) As Boolean
        If String.IsNullOrEmpty(target) OrElse Not targetExists Then Return False
        If Not target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) Then Return False
        If Not String.IsNullOrEmpty(windowsFolder) Then
            Dim installer = windowsFolder.TrimEnd("\"c) & "\Installer\"
            If target.StartsWith(installer, StringComparison.OrdinalIgnoreCase) Then Return False
        End If
        Dim lower = (If(name, "") & " " & IO.Path.GetFileName(target)).ToLowerInvariant()
        For Each word In New String() {"uninstall", "unins0", "dezinstal"}
            If lower.Contains(word) Then Return False
        Next
        Return True
    End Function

    ''' <summary>One entry per program and arguments, sorted by name; names made unique.</summary>
    Public Function Tidy(apps As IEnumerable(Of GuestApp)) As List(Of GuestApp)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim names As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim result As New List(Of GuestApp)
        ' A shortcut without a name takes the name of its program
        Dim named = apps.ToList()
        For Each app In named
            app.Name = If(app.Name, "").Trim()
            If app.Name = "" Then
                Dim fileName = app.Path.Substring(app.Path.LastIndexOfAny(New Char() {"\"c, "/"c}) + 1)
                Dim dot = fileName.LastIndexOf("."c)
                app.Name = If(dot > 0, fileName.Substring(0, dot), fileName)
            End If
        Next
        For Each app In named.OrderBy(Function(a) a.Name, StringComparer.CurrentCultureIgnoreCase)
            If Not seen.Add(app.Path & "|" & app.Arguments) Then Continue For
            Dim baseName = app.Name
            Dim unique = baseName
            Dim n = 2
            While Not names.Add(SafeFileName(unique))
                unique = baseName & " (" & n & ")"
                n += 1
            End While
            app.Name = unique
            result.Add(app)
        Next
        Return result
    End Function

    ' Programs of Windows itself that run in every session; they are not listed as open programs
    Private ReadOnly WindowsProcesses As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "rdpinit", "rdpshell", "rdpclip", "dwm", "csrss", "winlogon", "fontdrvhost", "sihost", "svchost", "taskhostw",
        "runtimebroker", "dllhost", "ctfmon", "conhost", "textinputhost", "shellexperiencehost", "startmenuexperiencehost",
        "searchhost", "searchapp", "applicationframehost", "systemsettings", "systemsettingsbroker", "backgroundtaskhost",
        "smartscreen", "securityhealthsystray", "useroobebroker", "lockapp", "logonui", "atbroker", "tabtip", "widgets",
        "widgetservice", "phoneexperiencehost", "crossdeviceservice", "crossdeviceresume", "msedgewebview2", "shellhost",
        "aggregatorhost", "wudfhost", "tsprogress", "userinit", "mobsync", "rdpinput", "tstheme", "dashost", "wmiprvse",
        "remoteapp guest", "idle", "system"}

    ''' <summary>
    ''' The programs of a session as shown to the user: the ones of Windows itself left out,
    ''' each name once, with a count when it runs several times, sorted.
    ''' </summary>
    Public Function ListPrograms(processNames As IEnumerable(Of String)) As List(Of String)
        Dim counts As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
        For Each name In processNames
            Dim text = If(name, "").Trim()
            If text = "" OrElse WindowsProcesses.Contains(text) Then Continue For
            Dim n As Integer
            counts.TryGetValue(text, n)
            counts(text) = n + 1
        Next
        Return counts.OrderBy(Function(p) p.Key, StringComparer.CurrentCultureIgnoreCase).
            Select(Function(p) If(p.Value > 1, p.Key & " (" & p.Value & ")", p.Key)).ToList()
    End Function

    ''' <summary>"VM11P\Stefan" and "stefan" name the same account; ".\" and the machine name count as no domain.</summary>
    Public Function SameAccount(a As String, b As String, machineName As String) As Boolean
        Return String.Equals(AccountKey(a, machineName), AccountKey(b, machineName), StringComparison.OrdinalIgnoreCase)
    End Function

    Private Function AccountKey(account As String, machineName As String) As String
        Dim domain As String = Nothing
        Dim user As String = Nothing
        SplitAccount(account, domain, user)
        If domain = "." OrElse String.Equals(domain, machineName, StringComparison.OrdinalIgnoreCase) Then domain = ""
        Return domain & "\" & user
    End Function

    ''' <summary>"domain\user" gives both parts; anything else is a user without a domain.</summary>
    Public Sub SplitAccount(account As String, ByRef domain As String, ByRef user As String)
        Dim text = If(account, "").Trim()
        Dim slash = text.IndexOf("\"c)
        If slash >= 0 Then
            domain = text.Substring(0, slash)
            user = text.Substring(slash + 1)
        Else
            domain = ""
            user = text
        End If
    End Sub

#Region "Report as XML"

    Public Function ToXml(report As GuestReport) As XDocument
        Dim root As New XElement("report",
            New XElement("state",
                New XAttribute("machine", report.State.MachineName),
                New XAttribute("toolVersion", report.State.ToolVersion),
                New XAttribute("wrapperActive", report.State.WrapperActive),
                New XAttribute("hostOptionsLevel", report.State.HostOptionsLevel),
                New XAttribute("remoteAppLimitMs", report.State.RemoteAppLimitMs),
                New XAttribute("allowAnyProgram", report.State.AllowAnyProgram)))
        For Each app In report.Apps
            Dim item As New XElement("app",
                New XAttribute("name", app.Name),
                New XAttribute("path", app.Path),
                New XAttribute("arguments", app.Arguments),
                New XAttribute("workingDirectory", app.WorkingDirectory),
                New XAttribute("icon", app.IconFile))
            If app.IconPng IsNot Nothing AndAlso app.IconPng.Length > 0 Then item.Add(New XElement("png", Convert.ToBase64String(app.IconPng)))
            root.Add(item)
        Next
        For Each session In report.Sessions
            Dim item As New XElement("session",
                New XAttribute("id", session.Id),
                New XAttribute("state", session.State),
                New XAttribute("console", If(session.IsConsole, "1", "0")))
            For Each program In session.Programs
                item.Add(New XElement("program", program))
            Next
            root.Add(item)
        Next
        Return New XDocument(root)
    End Function

    Private Function Attr(element As XElement, name As String) As String
        Dim a = element.Attribute(name)
        Return If(a Is Nothing, "", a.Value)
    End Function

    Public Function FromXml(doc As XDocument) As GuestReport
        Dim report As New GuestReport
        If doc.Root Is Nothing OrElse doc.Root.Name.LocalName <> "report" Then Throw New InvalidDataException("Not a report of RemoteApp Guest.")
        Dim state = doc.Root.Element("state")
        If state IsNot Nothing Then
            report.State.MachineName = Attr(state, "machine")
            report.State.ToolVersion = Attr(state, "toolVersion")
            report.State.WrapperActive = Attr(state, "wrapperActive")
            report.State.HostOptionsLevel = Attr(state, "hostOptionsLevel")
            report.State.RemoteAppLimitMs = Attr(state, "remoteAppLimitMs")
            report.State.AllowAnyProgram = Attr(state, "allowAnyProgram")
        End If
        For Each item In doc.Root.Elements("app")
            Dim app As New GuestApp With {
                .Name = Attr(item, "name"), .Path = Attr(item, "path"), .Arguments = Attr(item, "arguments"),
                .WorkingDirectory = Attr(item, "workingDirectory"), .IconFile = Attr(item, "icon")}
            Dim png = item.Element("png")
            If png IsNot Nothing Then
                Try
                    app.IconPng = Convert.FromBase64String(png.Value)
                Catch
                    app.IconPng = Nothing
                End Try
            End If
            If app.Name <> "" AndAlso app.Path <> "" Then report.Apps.Add(app)
        Next
        For Each item In doc.Root.Elements("session")
            Dim session As New GuestSession With {.State = Attr(item, "state"), .IsConsole = (Attr(item, "console") = "1")}
            Integer.TryParse(Attr(item, "id"), session.Id)
            For Each program In item.Elements("program")
                session.Programs.Add(program.Value)
            Next
            report.Sessions.Add(session)
        Next
        Return report
    End Function

    ''' <summary>
    ''' Saves a report into a folder: report.xml, and each icon as a PNG file next to it.
    ''' The file is written under another name first, so a reader never sees half of it.
    ''' </summary>
    Public Sub SaveToFolder(report As GuestReport, folder As String)
        Directory.CreateDirectory(folder)
        For Each app In report.Apps
            If app.IconPng Is Nothing OrElse app.IconPng.Length = 0 Then Continue For
            Try
                app.IconFile = SafeFileName(app.Name) & ".png"
                File.WriteAllBytes(IO.Path.Combine(folder, app.IconFile), app.IconPng)
            Catch
                app.IconFile = ""
            End Try
        Next
        ' The icons are files now; the XML keeps only their names
        Dim icons = report.Apps.Select(Function(a) a.IconPng).ToList()
        Try
            For Each app In report.Apps
                app.IconPng = Nothing
            Next
            Dim fileName = IO.Path.Combine(folder, ReportFileName)
            Dim temp = fileName & ".tmp"
            ToXml(report).Save(temp)
            If File.Exists(fileName) Then File.Delete(fileName)
            File.Move(temp, fileName)
        Finally
            For i = 0 To report.Apps.Count - 1
                report.Apps(i).IconPng = icons(i)
            Next
        End Try
    End Sub

    Public Function Load(fileName As String) As GuestReport
        Return FromXml(XDocument.Load(fileName))
    End Function

#End Region

#Region "Messages on the connection"

    ''' <summary>A message: its length as 4 bytes (big endian), then the bytes.</summary>
    Public Sub WriteFrame(stream As Stream, data As Byte())
        Dim length = data.Length
        stream.Write(New Byte() {CByte((length >> 24) And 255), CByte((length >> 16) And 255), CByte((length >> 8) And 255), CByte(length And 255)}, 0, 4)
        stream.Write(data, 0, length)
        stream.Flush()
    End Sub

    Private Sub ReadExactly(stream As Stream, buffer As Byte(), count As Integer)
        Dim done = 0
        While done < count
            Dim got = stream.Read(buffer, done, count - done)
            If got <= 0 Then Throw New EndOfStreamException("The connection was closed before the whole message arrived.")
            done += got
        End While
    End Sub

    ''' <summary>Reads one message; a length above maxBytes is refused before anything is allocated for it.</summary>
    Public Function ReadFrame(stream As Stream, maxBytes As Integer) As Byte()
        Dim header(3) As Byte
        ReadExactly(stream, header, 4)
        Dim length = (CLng(header(0)) << 24) Or (CLng(header(1)) << 16) Or (CLng(header(2)) << 8) Or CLng(header(3))
        If length > maxBytes Then Throw New InvalidDataException("The message is longer than allowed (" & length & " bytes).")
        Dim data(CInt(length) - 1) As Byte
        ReadExactly(stream, data, CInt(length))
        Return data
    End Function

    ''' <summary>
    ''' Asks RemoteApp Guest on a VM for a report. credential is a Windows account of the VM.
    ''' Throws GuestException with the reason when there is no report.
    ''' </summary>
    Public Function Ask(host As String, port As Integer, credential As NetworkCredential, command As String, timeoutMs As Integer) As GuestReport
        Dim client As TcpClient = Nothing
        Try
            client = ConnectAny(host, port, Math.Min(timeoutMs, 4000))
            If client Is Nothing Then Throw New GuestException(GuestProblem.Unreachable, "Nothing answers on port " & port & " of " & host & ".")
            client.ReceiveTimeout = timeoutMs
            client.SendTimeout = timeoutMs
            Using secure As New NegotiateStream(client.GetStream(), False)
                Try
                    secure.AuthenticateAsClient(credential, "", ProtectionLevel.EncryptAndSign, TokenImpersonationLevel.Identification)
                Catch ex As System.Security.Authentication.AuthenticationException
                    Throw New GuestException(GuestProblem.Refused, ex.Message)
                Catch ex As IOException
                    ' The service closes the connection when it does not accept the account
                    Throw New GuestException(GuestProblem.Refused, ex.Message)
                End Try
                If Not secure.IsEncrypted OrElse Not secure.IsSigned Then Throw New GuestException(GuestProblem.BadAnswer, "The connection is not encrypted and signed.")
                Try
                    WriteFrame(secure, System.Text.Encoding.ASCII.GetBytes(command))
                    Dim answer = ReadFrame(secure, MaxAnswerBytes)
                    Using memory As New MemoryStream(answer)
                        Return FromXml(XDocument.Load(memory))
                    End Using
                Catch ex As GuestException
                    Throw
                Catch ex As EndOfStreamException
                    ' Signed in, then closed without an answer: the account is not accepted (guest or anonymous)
                    Throw New GuestException(GuestProblem.Refused, ex.Message)
                Catch ex As Exception
                    Throw New GuestException(GuestProblem.BadAnswer, ex.Message)
                End Try
            End Using
        Finally
            If client IsNot Nothing Then client.Close()
        End Try
    End Function

    ''' <summary>
    ''' Connects to the first address of the name that answers; Nothing when none does.
    ''' Each address gets a socket of its own kind: a TcpClient made without one tries IPv4 only.
    ''' </summary>
    Public Function ConnectAny(host As String, port As Integer, timeoutMs As Integer) As TcpClient
        Dim addresses As IPAddress()
        Try
            addresses = Dns.GetHostAddresses(host)
        Catch
            Return Nothing
        End Try
        For Each address In addresses
            Dim client As New TcpClient(address.AddressFamily)
            Try
                Dim pending = client.BeginConnect(address, port, Nothing, Nothing)
                If pending.AsyncWaitHandle.WaitOne(timeoutMs) Then
                    client.EndConnect(pending)
                    If client.Connected Then Return client
                End If
            Catch
                ' Refused or unreachable on this address
            End Try
            client.Close()
        Next
        Return Nothing
    End Function

#End Region

    ''' <summary>
    ''' What RemoteApp Tray should tell the user about the VM; an empty list when all is well.
    ''' trayVersion is the version of RemoteApp Tray, to notice an older RemoteApp Tool in the VM.
    ''' </summary>
    Public Function StateProblems(state As GuestState, trayVersion As String) As List(Of String)
        Dim problems As New List(Of String)
        If state Is Nothing Then Return problems
        Dim guest As Version = Nothing
        Dim tray As Version = Nothing
        If Version.TryParse(state.ToolVersion, guest) AndAlso Version.TryParse(trayVersion, tray) AndAlso guest < tray Then
            problems.Add("RemoteApp Tool in the VM is older (" & state.ToolVersion & "): unpack version " & trayVersion & " in the VM and start RemoteApp Tool")
        End If
        If state.HostOptionsLevel = "0" Then problems.Add("the recommended settings were never applied in the VM: start RemoteApp Tool in the VM")
        If state.AllowAnyProgram = "0" Then problems.Add("'Allow any program' is off in the VM, so apps added from here do not start: start RemoteApp Tool in the VM")
        If state.RemoteAppLimitMs <> "" AndAlso state.RemoteAppLimitMs <> "-1" AndAlso state.RemoteAppLimitMs <> "0" Then
            problems.Add("the RemoteApp logoff limit is set in the VM: sessions cut off with apps open are ended after it")
        End If
        If state.WrapperActive = "0" Then problems.Add("the RDP wrapper is off: one session at a time in the VM")
        Return problems
    End Function

End Module
