Imports System.IO
Imports System.Xml.Linq

''' <summary>An application found in the Start Menu of the VM.</summary>
Public Class GuestApp
    Public Name As String = ""
    Public Path As String = ""
    Public Arguments As String = ""
    Public WorkingDirectory As String = ""
    ''' <summary>File name of the icon (PNG) next to the report; empty when there is none.</summary>
    Public IconFile As String = ""
End Class

''' <summary>What RemoteApp Guest reports about the VM. Text values are empty when they could not be read.</summary>
Public Class GuestState
    Public MachineName As String = ""
    Public ToolVersion As String = ""
    ''' <summary>"1" when the Remote Desktop service uses the RDP wrapper, "0" when not.</summary>
    Public WrapperActive As String = ""
    ''' <summary>Value of HostOptionsSaved; "0" when Host Options was never saved.</summary>
    Public HostOptionsLevel As String = ""
    ''' <summary>RemoteAppLogoffTimeLimit in milliseconds; "-1" when not configured.</summary>
    Public RemoteAppLimitMs As String = ""
End Class

Public Class GuestReport
    Public State As New GuestState
    Public Apps As New List(Of GuestApp)
    ''' <summary>Titles of the application windows open in the session, as "Title (process)".</summary>
    Public Windows As New List(Of String)
End Class

''' <summary>
''' The report exchanged between RemoteApp Guest (in the VM) and RemoteApp Tray (on the host),
''' written by the guest into a folder of the host through the redirected drive (\\tsclient).
''' </summary>
Public Module GuestData

    Public Const ReportFileName As String = "report.xml"
    Public Const ErrorFileName As String = "error.txt"
    ''' <summary>Name of the RemoteApp entry that Host Options publishes for RemoteApp Guest.</summary>
    Public Const GuestAppName As String = "RemoteAppToolGuest"
    Public Const GuestExeName As String = "RemoteApp Guest.exe"
    Public Const TsClientPrefix As String = "\\tsclient\"

    ''' <summary>
    ''' The path of a folder of this computer as the VM sees it through drive redirection:
    ''' C:\Users\me\x becomes \\tsclient\C\Users\me\x. Nothing for a path that is not on a lettered drive.
    ''' </summary>
    Public Function ToTsClientPath(localPath As String) As String
        If String.IsNullOrEmpty(localPath) OrElse localPath.Length < 3 Then Return Nothing
        If Not Char.IsLetter(localPath(0)) OrElse localPath(1) <> ":"c OrElse localPath(2) <> "\"c Then Return Nothing
        Return TsClientPrefix & Char.ToUpperInvariant(localPath(0)) & localPath.Substring(2)
    End Function

    ''' <summary>The guest writes only into folders of the client computer.</summary>
    Public Function IsExchangeFolder(folder As String) As Boolean
        If String.IsNullOrEmpty(folder) Then Return False
        If folder.Contains("..") Then Return False
        Return folder.StartsWith(TsClientPrefix, StringComparison.OrdinalIgnoreCase) AndAlso folder.Length > TsClientPrefix.Length + 2
    End Function

    ''' <summary>A name usable as a file name, without the characters Windows does not allow.</summary>
    Public Function SafeFileName(name As String) As String
        If name Is Nothing Then name = ""
        Dim result As New Text.StringBuilder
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

    Public Sub Save(report As GuestReport, fileName As String)
        Dim root As New XElement("report",
            New XElement("state",
                New XAttribute("machine", report.State.MachineName),
                New XAttribute("toolVersion", report.State.ToolVersion),
                New XAttribute("wrapperActive", report.State.WrapperActive),
                New XAttribute("hostOptionsLevel", report.State.HostOptionsLevel),
                New XAttribute("remoteAppLimitMs", report.State.RemoteAppLimitMs)))
        For Each app In report.Apps
            root.Add(New XElement("app",
                New XAttribute("name", app.Name),
                New XAttribute("path", app.Path),
                New XAttribute("arguments", app.Arguments),
                New XAttribute("workingDirectory", app.WorkingDirectory),
                New XAttribute("icon", app.IconFile)))
        Next
        For Each title In report.Windows
            root.Add(New XElement("window", title))
        Next
        ' Written under another name first: the reader waits for the final name
        Dim temp = fileName & ".tmp"
        Dim doc As New XDocument(root)
        doc.Save(temp)
        If File.Exists(fileName) Then File.Delete(fileName)
        File.Move(temp, fileName)
    End Sub

    Private Function Attr(element As XElement, name As String) As String
        Dim a = element.Attribute(name)
        Return If(a Is Nothing, "", a.Value)
    End Function

    Public Function Load(fileName As String) As GuestReport
        Dim report As New GuestReport
        Dim doc = XDocument.Load(fileName)
        Dim state = doc.Root.Element("state")
        If state IsNot Nothing Then
            report.State.MachineName = Attr(state, "machine")
            report.State.ToolVersion = Attr(state, "toolVersion")
            report.State.WrapperActive = Attr(state, "wrapperActive")
            report.State.HostOptionsLevel = Attr(state, "hostOptionsLevel")
            report.State.RemoteAppLimitMs = Attr(state, "remoteAppLimitMs")
        End If
        For Each item In doc.Root.Elements("app")
            Dim app As New GuestApp With {
                .Name = Attr(item, "name"), .Path = Attr(item, "path"), .Arguments = Attr(item, "arguments"),
                .WorkingDirectory = Attr(item, "workingDirectory"), .IconFile = Attr(item, "icon")}
            If app.Name <> "" AndAlso app.Path <> "" Then report.Apps.Add(app)
        Next
        For Each item In doc.Root.Elements("window")
            report.Windows.Add(item.Value)
        Next
        Return report
    End Function

    ''' <summary>
    ''' What RemoteApp Tray should tell the user about the VM; an empty list when all is well.
    ''' trayVersion is the version of RemoteApp Tray, to notice an older RemoteApp Tool in the VM.
    ''' </summary>
    Public Function StateProblems(state As GuestState, trayVersion As String) As List(Of String)
        Dim problems As New List(Of String)
        If state Is Nothing Then Return problems
        If state.HostOptionsLevel = "0" Then problems.Add("Host Options was never saved in the VM")
        If state.RemoteAppLimitMs <> "" AndAlso state.RemoteAppLimitMs <> "-1" AndAlso state.RemoteAppLimitMs <> "0" Then
            problems.Add("the RemoteApp logoff limit is set in the VM: sessions cut off with apps open are ended after it")
        End If
        If state.WrapperActive = "0" Then problems.Add("the RDP wrapper is off: one session at a time in the VM")
        Dim guest As Version = Nothing
        Dim tray As Version = Nothing
        If Version.TryParse(state.ToolVersion, guest) AndAlso Version.TryParse(trayVersion, tray) AndAlso guest < tray Then
            problems.Add("RemoteApp Tool in the VM is older (" & state.ToolVersion & ") than RemoteApp Tray (" & trayVersion & ")")
        End If
        Return problems
    End Function

End Module
