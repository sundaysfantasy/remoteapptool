''' <summary>A change RemoteApp Tool offers to make on this computer.</summary>
Public Class PendingChange
    Public Id As String = ""
    Public Title As String = ""
    ''' <summary>What the change does, in plain words.</summary>
    Public ChangeText As String = ""
    ''' <summary>What was found on the computer.</summary>
    Public Found As String = ""
    Public NeedsRestart As Boolean
    Public Ticked As Boolean = True
End Class

''' <summary>
''' Shown when RemoteApp Tool starts and something on this computer is not set as remote apps need.
''' Lists the changes with a tick each; Apply makes the ticked ones, the unticked ones are not offered again.
''' </summary>
Public Class PendingChangesWindow
    Inherits Form

    Private ReadOnly Changes As List(Of PendingChange)
    Private ReadOnly Boxes As New List(Of CheckBox)

    Public Sub New(changes As List(Of PendingChange))
        Me.Changes = changes
        Text = "RemoteApp Tool"
        Font = UiFont(9)
        BackColor = WindowBack
        StartPosition = FormStartPosition.CenterParent
        ClientSize = New Size(Px(760), Px(620))
        MinimumSize = New Size(Px(640), Px(420))
        MinimizeBox = False
        MaximizeBox = False

        Dim flow As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .AutoScroll = True, .Padding = New Padding(Px(24), Px(0), Px(24), Px(0)), .BackColor = WindowBack}
        For Each change In changes
            Dim box = MakeToggle()
            box.Checked = change.Ticked
            Boxes.Add(box)
            Dim text = change.ChangeText
            If change.NeedsRestart Then text &= "  Needs a restart of Windows."
            flow.Controls.Add(MakeSettingCard(change.Title, text, box, "Now: " & change.Found))
        Next
        AddHandler flow.Resize, Sub(s, e) FitCards(flow)

        Dim footer As New Panel With {.Dock = DockStyle.Bottom, .Height = Px(64), .Padding = New Padding(Px(24), Px(14), Px(24), Px(14)), .BackColor = WindowBack}
        Dim right As New FlowLayoutPanel With {.Dock = DockStyle.Right, .Width = Px(360), .FlowDirection = FlowDirection.RightToLeft, .WrapContents = False}
        Dim applyButton = MakeButton("Apply", True)
        Dim laterButton = MakeButton("Not now")
        right.Controls.Add(applyButton)
        right.Controls.Add(laterButton)
        footer.Controls.Add(right)
        AcceptButton = applyButton
        CancelButton = laterButton
        AddHandler applyButton.Click, Sub(s, e)
                                          For i = 0 To changes.Count - 1
                                              changes(i).Ticked = Boxes(i).Checked
                                          Next
                                          DialogResult = DialogResult.OK
                                          Close()
                                      End Sub
        AddHandler laterButton.Click, Sub(s, e) Close()

        Controls.Add(flow)
        Controls.Add(footer)
        Controls.Add(MakeHeader("Set up this computer for remote apps",
                                "RemoteApp Tool will make the changes that are switched on. Switch off what you do not want; it is not offered again, and stays available in Tools > Host Options."))
        AddHandler Shown, Sub(s, e) FitCards(flow)
    End Sub

    Private Shared Sub FitCards(flow As FlowLayoutPanel)
        Dim width = flow.ClientSize.Width - flow.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth
        For Each c As Control In flow.Controls
            c.Width = width
            Dim card = TryCast(c, Card)
            If card IsNot Nothing Then card.PerformLayout()
        Next
    End Sub

End Class
