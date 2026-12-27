''' <summary>Asks for the address of a VM to add to RemoteApp Tray.</summary>
Public Class AddVmWindow
    Inherits Form

    Private ReadOnly AddressBox As TextBox
    Private ReadOnly PortBox As TextBox

    Public Result As VmInfo

    Public Sub New()
        Text = "Add VM"
        Font = UiFont(9)
        BackColor = WindowBack
        StartPosition = FormStartPosition.CenterScreen
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        ClientSize = New Size(Px(560), Px(330))

        Dim body As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .Padding = New Padding(Px(24), Px(0), Px(24), Px(0)), .BackColor = WindowBack}
        AddressBox = New TextBox With {.BorderStyle = BorderStyle.FixedSingle}
        PortBox = New TextBox With {.BorderStyle = BorderStyle.FixedSingle, .Text = RdpBuilder.DefaultPort.ToString()}
        body.Controls.Add(MakeSettingCard("Address", "Name or IP address of the VM, for example VM11P or 192.168.29.130.", AddressBox))
        body.Controls.Add(MakeSettingCard("Port", "Remote Desktop port of the VM; 3389 unless it was changed.", PortBox))
        AddHandler body.Resize, Sub(s, e)
                                    For Each c As Control In body.Controls
                                        c.Width = body.ClientSize.Width - body.Padding.Horizontal
                                    Next
                                End Sub

        Dim footer As New Panel With {.Dock = DockStyle.Bottom, .Height = Px(64), .Padding = New Padding(Px(24), Px(14), Px(24), Px(14)), .BackColor = WindowBack}
        Dim right As New FlowLayoutPanel With {.Dock = DockStyle.Right, .Width = Px(300), .FlowDirection = FlowDirection.RightToLeft, .WrapContents = False}
        Dim addButton = MakeButton("Add", True)
        Dim cancelButton = MakeButton("Cancel")
        right.Controls.Add(addButton)
        right.Controls.Add(cancelButton)
        footer.Controls.Add(right)
        AcceptButton = addButton
        Me.CancelButton = cancelButton
        AddHandler addButton.Click, Sub(s, e) Accept()
        AddHandler cancelButton.Click, Sub(s, e) Close()

        Controls.Add(body)
        Controls.Add(footer)
        Controls.Add(MakeHeader("Add VM", "In the VM, unpack the archive, start RemoteApp Tool once and accept the changes it offers."))
    End Sub

    Private Sub Accept()
        Dim host As String = Nothing
        Dim port As Integer
        RdpBuilder.SplitAddress(AddressBox.Text, host, port)
        If host = "" OrElse host.IndexOfAny(New Char() {" "c, "\"c, "/"c}) >= 0 Then
            MessageBox.Show("Enter the name or the IP address of the VM.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        Dim typedPort As Integer
        If Not Integer.TryParse(PortBox.Text.Trim(), typedPort) OrElse typedPort < 1 OrElse typedPort > 65535 Then
            MessageBox.Show("The port is a number between 1 and 65535.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        ' A port typed in the address ("vm:3390") wins over the unchanged port box
        If port = RdpBuilder.DefaultPort Then port = typedPort
        Result = New VmInfo With {.Host = host.ToLowerInvariant(), .Port = port}
        DialogResult = DialogResult.OK
        Close()
    End Sub

End Class

''' <summary>The programs RemoteApp Guest found in a VM; the ticked ones get an entry in the menu.</summary>
Public Class AppPickerWindow
    Inherits Form

    Private ReadOnly List As ListView
    Private ReadOnly Apps As List(Of GuestApp)

    Public Selected As New List(Of GuestApp)

    Public Sub New(host As String, apps As List(Of GuestApp), iconFolder As String, ticked As HashSet(Of String))
        Me.Apps = apps
        Text = "Apps of " & host
        Font = UiFont(9)
        BackColor = WindowBack
        StartPosition = FormStartPosition.CenterScreen
        ClientSize = New Size(Px(760), Px(600))
        MinimumSize = New Size(Px(560), Px(400))
        MinimizeBox = False
        Icon = Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath)

        Dim images As New ImageList With {.ImageSize = New Size(Px(20), Px(20)), .ColorDepth = ColorDepth.Depth32Bit}
        List = New ListView With {
            .Dock = DockStyle.Fill, .View = View.Details, .CheckBoxes = True, .FullRowSelect = True,
            .HeaderStyle = ColumnHeaderStyle.Nonclickable, .BorderStyle = BorderStyle.FixedSingle, .SmallImageList = images, .Font = UiFont(9.5)}
        List.Columns.Add("Program", Px(280))
        List.Columns.Add("Path in the VM", Px(420))
        For Each app In apps
            Dim item As New ListViewItem(app.Name) With {.Tag = app, .Checked = ticked.Contains(GuestData.SafeFileName(app.Name))}
            item.SubItems.Add(If(app.Arguments.Trim() = "", app.Path, app.Path & " " & app.Arguments))
            Try
                If app.IconFile <> "" Then
                    Dim file = Path.Combine(iconFolder, app.IconFile)
                    If IO.File.Exists(file) Then
                        Using stream As New MemoryStream(IO.File.ReadAllBytes(file))
                            Using loaded = Image.FromStream(stream)
                                images.Images.Add(app.Name, New Bitmap(loaded))
                            End Using
                        End Using
                        item.ImageKey = app.Name
                    End If
                End If
            Catch
            End Try
            List.Items.Add(item)
        Next

        Dim listHost As New Panel With {.Dock = DockStyle.Fill, .Padding = New Padding(Px(24), Px(0), Px(24), Px(0)), .BackColor = WindowBack}
        listHost.Controls.Add(List)

        Dim footer As New Panel With {.Dock = DockStyle.Bottom, .Height = Px(64), .Padding = New Padding(Px(24), Px(14), Px(24), Px(14)), .BackColor = WindowBack}
        Dim right As New FlowLayoutPanel With {.Dock = DockStyle.Right, .Width = Px(300), .FlowDirection = FlowDirection.RightToLeft, .WrapContents = False}
        Dim saveButton = MakeButton("Save", True)
        Dim cancelButton = MakeButton("Cancel")
        right.Controls.Add(saveButton)
        right.Controls.Add(cancelButton)
        footer.Controls.Add(right)
        AcceptButton = saveButton
        Me.CancelButton = cancelButton
        AddHandler saveButton.Click, Sub(s, e)
                                         For Each item As ListViewItem In List.Items
                                             If item.Checked Then Selected.Add(CType(item.Tag, GuestApp))
                                         Next
                                         DialogResult = DialogResult.OK
                                         Close()
                                     End Sub
        AddHandler cancelButton.Click, Sub(s, e) Close()

        Controls.Add(listHost)
        Controls.Add(footer)
        Controls.Add(MakeHeader("Apps of " & host, apps.Count & " programs found in the Start Menu of the VM. Tick the ones to show in the menu of RemoteApp Tray."))
    End Sub

End Class
