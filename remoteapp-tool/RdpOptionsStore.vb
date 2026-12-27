''' <summary>
''' The additional RDP options kept between runs (setting SavedRDPOptions).
''' A row is: key, name in the .rdp file, type (i or s), value.
''' Saved text: empty = the recommended options; "(none)" = no options;
''' otherwise one row per line, the four fields separated by "|".
''' </summary>
Public Module RdpOptionsStore

    Public Const NoneMarker As String = "(none)"

    Private ReadOnly LineBreaks As Char() = {ChrW(13), ChrW(10)}

    ''' <summary>Options used by a new install, by Reset and by Recommended.</summary>
    Public Function Recommended() As String(,)
        Return New String(,) {
            {"disableremoteappcapscheck", "disableremoteappcapscheck", "i", "1"},
            {"drivestoredirect", "drivestoredirect", "s", "*"},
            {"redirectcomports", "redirectcomports", "i", "1"},
            {"use_multimon", "use multimon", "i", "1"},
            {"connection_type", "connection type", "i", "6"},
            {"allow_font_smoothing", "allow font smoothing", "i", "1"},
            {"networkautodetect", "networkautodetect", "i", "0"}
        }
    End Function

    ''' <summary>The default list of versions up to 6.5.2.0, as "name=value".</summary>
    Private ReadOnly LegacyDefault As String() = {
        "disableremoteappcapscheck=1",
        "drivestoredirect=*",
        "prompt for credentials=1",
        "promptcredentialonce=0",
        "redirectcomports=1",
        "span monitors=1",
        "use multimon=1"
    }

    ''' <summary>
    ''' Options always written to the .rdp file, with the value the options window shows
    ''' when they were not changed. For these the default in the Microsoft documentation
    ''' differs from the one shown, so leaving the line out would not give the shown value.
    ''' </summary>
    Private ReadOnly ExplicitRows As String(,) = {
        {"redirectclipboard", "redirectclipboard", "i", "1"},
        {"redirectprinters", "redirectprinters", "i", "1"},
        {"redirectcomports", "redirectcomports", "i", "0"},
        {"devicestoredirect", "devicestoredirect", "s", ""},
        {"use_multimon", "use multimon", "i", "0"}
    }

    ''' <summary>The value the options window shows for an always written option; Nothing for other options.</summary>
    Public Function ExplicitDefault(rdpName As String) As String
        For r = 0 To ExplicitRows.GetLength(0) - 1
            If String.Equals(ExplicitRows(r, 1), rdpName, StringComparison.OrdinalIgnoreCase) Then Return ExplicitRows(r, 3)
        Next
        Return Nothing
    End Function

    ''' <summary>Number of option rows; arrays of another shape count as empty.</summary>
    Public Function RowCount(rows As String(,)) As Integer
        If rows Is Nothing OrElse rows.GetLength(1) < 4 Then Return 0
        Return rows.GetLength(0)
    End Function

    Private Function ReadRows(text As String) As List(Of String())
        Dim result As New List(Of String())
        If text Is Nothing Then Return result
        For Each line In text.Split(LineBreaks, StringSplitOptions.RemoveEmptyEntries)
            ' At most four fields, so a value may contain "|"
            Dim fields = line.Split(New Char() {"|"c}, 4)
            If fields.Length = 4 AndAlso fields(1).Trim() <> "" Then result.Add(fields)
        Next
        Return result
    End Function

    Private Function ToArray(list As List(Of String())) As String(,)
        Dim rows(list.Count - 1, 3) As String
        For r = 0 To list.Count - 1
            For c = 0 To 3
                rows(r, c) = list(r)(c)
            Next
        Next
        Return rows
    End Function

    ''' <summary>
    ''' Saved text to rows. Empty text, or text without any valid row, gives the
    ''' recommended options; "(none)" gives zero rows.
    ''' </summary>
    Public Function Parse(text As String) As String(,)
        If text IsNot Nothing AndAlso text.Trim() = NoneMarker Then Return ToArray(New List(Of String()))
        Dim list = ReadRows(text)
        If list.Count = 0 Then Return Recommended()
        Return ToArray(list)
    End Function

    ''' <summary>Rows to saved text; zero rows are saved as "(none)".</summary>
    Public Function Serialize(rows As String(,)) As String
        Dim count = RowCount(rows)
        If count = 0 Then Return NoneMarker
        Dim lines As New List(Of String)
        For r = 0 To count - 1
            lines.Add(String.Join("|", New String() {rows(r, 0), rows(r, 1), rows(r, 2), rows(r, 3)}))
        Next
        Return String.Join(ChrW(13) & ChrW(10), lines.ToArray())
    End Function

    ''' <summary>
    ''' The lines added to the .rdp file (name:type:value): the rows, then the always
    ''' written options that are not among the rows.
    ''' </summary>
    Public Function ToRdpLines(rows As String(,)) As String
        Dim lines As New List(Of String)
        Dim names As New List(Of String)
        For r = 0 To RowCount(rows) - 1
            lines.Add(rows(r, 1) & ":" & rows(r, 2) & ":" & rows(r, 3))
            names.Add(rows(r, 1).Trim().ToLowerInvariant())
        Next
        For r = 0 To ExplicitRows.GetLength(0) - 1
            If Not names.Contains(ExplicitRows(r, 1)) Then
                lines.Add(ExplicitRows(r, 1) & ":" & ExplicitRows(r, 2) & ":" & ExplicitRows(r, 3))
            End If
        Next
        Return String.Join(ChrW(13) & ChrW(10), lines.ToArray())
    End Function

    ''' <summary>
    ''' True when the saved text is the default list of versions up to 6.5.2.0, whole
    ''' or as the options window saves it (it drops unknown names and values equal to
    ''' its own defaults): only rows of that list, with both credential rows present.
    ''' </summary>
    Public Function IsLegacyDefault(text As String) As Boolean
        Dim list = ReadRows(text)
        If list.Count = 0 Then Return False
        Dim seen As New List(Of String)
        For Each fields In list
            Dim pair = fields(1).Trim().ToLowerInvariant() & "=" & fields(3).Trim()
            If Array.IndexOf(LegacyDefault, pair) < 0 Then Return False
            seen.Add(pair)
        Next
        Return seen.Contains("prompt for credentials=1") AndAlso seen.Contains("promptcredentialonce=0")
    End Function

End Module

''' <summary>Rules for the two address fields of Create Client Connection.</summary>
Public Module RdpAddress

    Private Function Same(a As String, b As String) As Boolean
        If a Is Nothing Then a = ""
        If b Is Nothing Then b = ""
        Return String.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' True when the alternate address was not set apart by the user: it is empty, equal to
    ''' the server address it was filled from, or the name of this computer (the old automatic value).
    ''' </summary>
    Public Function FollowsServer(alternate As String, previousServer As String, computerName As String) As Boolean
        Return Same(alternate, "") OrElse Same(alternate, previousServer) OrElse Same(alternate, computerName)
    End Function

    ''' <summary>The alternate address for the .rdp file: empty (not written) when it is the server address.</summary>
    Public Function AlternateToWrite(server As String, alternate As String) As String
        If Same(alternate, "") OrElse Same(alternate, server) Then Return ""
        Return alternate.Trim()
    End Function

End Module
