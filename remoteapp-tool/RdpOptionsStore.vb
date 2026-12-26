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

    ''' <summary>The lines added to the .rdp file (name:type:value).</summary>
    Public Function ToRdpLines(rows As String(,)) As String
        Dim lines As New List(Of String)
        For r = 0 To RowCount(rows) - 1
            lines.Add(rows(r, 1) & ":" & rows(r, 2) & ":" & rows(r, 3))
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
