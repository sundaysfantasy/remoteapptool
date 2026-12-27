''' <summary>
''' Builds the lines of the .rdp files RemoteApp Tray writes itself: programs added from the
''' list of a VM, and the connection that starts RemoteApp Guest. No window and no file access.
''' </summary>
Public Module RdpBuilder

    Public Const DefaultPort As Integer = 3389

    ''' <summary>"vm:3390" gives vm and 3390; an address without a port gives 3389.</summary>
    Public Sub SplitAddress(address As String, ByRef host As String, ByRef port As Integer)
        host = If(address, "").Trim()
        port = DefaultPort
        Dim colon = host.LastIndexOf(":"c)
        ' One colon only: an IPv6 address has several and is taken whole
        If colon > 0 AndAlso host.IndexOf(":"c) = colon Then
            Dim number As Integer
            If Integer.TryParse(host.Substring(colon + 1), number) AndAlso number > 0 AndAlso number < 65536 Then
                port = number
                host = host.Substring(0, colon)
            End If
        End If
    End Sub

    Private Function PropertyOf(line As String) As String
        Dim colon = line.IndexOf(":"c)
        Return If(colon < 0, line, line.Substring(0, colon)).Trim().ToLowerInvariant()
    End Function

    Private Sub SetLine(lines As List(Of String), line As String)
        Dim name = PropertyOf(line)
        lines.RemoveAll(Function(x) PropertyOf(x) = name)
        lines.Add(line)
    End Sub

    Private Sub AddIfMissing(lines As List(Of String), line As String)
        Dim name = PropertyOf(line)
        If Not lines.Any(Function(x) PropertyOf(x) = name) Then lines.Add(line)
    End Sub

    ''' <summary>Address and options of a connection to a VM, as a RemoteApp connection.</summary>
    Public Function BaseLines(address As String, port As Integer, options As String(,)) As List(Of String)
        Dim lines As New List(Of String)
        lines.Add("full address:s:" & address)
        If port <> DefaultPort Then lines.Add("server port:i:" & port)
        lines.Add("alternate shell:s:rdpinit.exe")
        For Each line In RdpOptionsStore.ToRdpLines(options).Split(New Char() {ChrW(13), ChrW(10)}, StringSplitOptions.RemoveEmptyEntries)
            SetLine(lines, line)
        Next
        ' Needed when the program is not on the list of published programs
        AddIfMissing(lines, "disableremoteappcapscheck:i:1")
        Return lines
    End Function

    ''' <summary>
    ''' A program of the VM started by its full path. The VM must allow programs that are not
    ''' published ("Allow any program" in Host Options).
    ''' </summary>
    Public Function AppLines(address As String, port As Integer, app As GuestApp, options As String(,)) As List(Of String)
        Dim lines = BaseLines(address, port, options)
        SetLine(lines, "remoteapplicationmode:i:1")
        SetLine(lines, "remoteapplicationprogram:s:" & app.Path)
        SetLine(lines, "remoteapplicationname:s:" & app.Name)
        If app.Arguments.Trim() <> "" Then SetLine(lines, "remoteapplicationcmdline:s:" & app.Arguments.Trim())
        ' The folder of the shortcut, unless the options of the VM set one
        If app.WorkingDirectory.Trim() <> "" Then AddIfMissing(lines, "shell working directory:s:" & app.WorkingDirectory.Trim())
        Return lines
    End Function

    ''' <summary>
    ''' Starts RemoteApp Guest with a command and the folder it writes to. The drives of this
    ''' computer are redirected in this connection whatever the options say: the report comes through them.
    ''' </summary>
    Public Function GuestLines(baseLines As IEnumerable(Of String), command As String, tsClientFolder As String) As List(Of String)
        Dim lines = baseLines.Where(Function(x) Not PropertyOf(x).StartsWith("remoteapplication")).ToList()
        SetLine(lines, "remoteapplicationmode:i:1")
        SetLine(lines, "remoteapplicationprogram:s:||" & GuestData.GuestAppName)
        SetLine(lines, "remoteapplicationname:s:RemoteApp Guest")
        SetLine(lines, "remoteapplicationcmdline:s:" & command & " """ & tsClientFolder & """")
        SetLine(lines, "drivestoredirect:s:*")
        AddIfMissing(lines, "disableremoteappcapscheck:i:1")
        Return lines
    End Function

End Module
