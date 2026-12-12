''' <summary>Settings of RemoteApp Tray and of this computer as a Remote Desktop client.</summary>
Public Class SettingsWindow
    Inherits Form

    Private ReadOnly StartToggle As CheckBox
    Private ReadOnly TaskbarToggle As CheckBox
    Private ReadOnly ClassicToggle As CheckBox
    Private ReadOnly FolderBox As TextBox
    Private ReadOnly Flow As FlowLayoutPanel
    Private Loading As Boolean

    Public Sub New()
        Text = "RemoteApp Tray"
        Font = UiFont(9)
        BackColor = WindowBack
        StartPosition = FormStartPosition.CenterScreen
        ClientSize = New Size(Px(760), Px(520))
        MinimumSize = New Size(Px(620), Px(440))
        MaximizeBox = False
        Icon = Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath)

        Dim host As New Panel With {.Dock = DockStyle.Fill, .AutoScroll = True, .Padding = New Padding(Px(24), Px(0), Px(24), Px(16)), .BackColor = WindowBack}
        Flow = New FlowLayoutPanel With {.FlowDirection = FlowDirection.TopDown, .WrapContents = False, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Location = New Point(Px(24), Px(0)), .BackColor = WindowBack}
        host.Controls.Add(Flow)
        AddHandler host.Resize, Sub(s, e)
                                    Dim w = Math.Max(Px(300), host.ClientSize.Width - host.Padding.Horizontal)
                                    For Each c As Control In Flow.Controls
                                        c.Width = w
                                    Next
                                End Sub

        Flow.Controls.Add(MakeSectionHeader("General"))
        StartToggle = MakeToggle()
        Flow.Controls.Add(MakeSettingCard("Start with Windows", "Starts RemoteApp Tray when you sign in to this computer.", StartToggle))

        TaskbarToggle = MakeToggle()
        Flow.Controls.Add(MakeSettingCard("Show icon on the taskbar", "Keeps the icon next to the clock instead of in the hidden icons menu (the arrow).", TaskbarToggle))

        FolderBox = New TextBox With {.BorderStyle = BorderStyle.FixedSingle, .ReadOnly = True, .BackColor = Color.White}
        Dim folderCard = MakeSettingCard("Apps folder", "The .rdp files in this folder are listed in the menu. Click the box to choose another folder.", FolderBox)
        Flow.Controls.Add(folderCard)
        AddHandler FolderBox.Click, Sub(s, e) ChooseFolder()

        Flow.Controls.Add(MakeSectionHeader("Remote Desktop connection dialog"))
        ClassicToggle = MakeToggle()
        Flow.Controls.Add(MakeSettingCard("Use the connection settings from the .rdp file",
            "Since the April 2026 Windows update, every .rdp file opens a dialog with clipboard, drives and other redirections turned off. On: the previous dialog, redirections as set in the file. Applies to all .rdp files on this computer and needs administrator rights.",
            ClassicToggle))

        Dim footer As New Panel With {.Dock = DockStyle.Bottom, .Height = Px(64), .Padding = New Padding(Px(24), Px(14), Px(24), Px(14)), .BackColor = WindowBack}
        Dim closeButton = MakeButton("Close", True)
        closeButton.Dock = DockStyle.Right
        footer.Controls.Add(closeButton)
        AddHandler closeButton.Click, Sub(s, e) Close()
        CancelButton = closeButton

        Controls.Add(host)
        Controls.Add(footer)
        Controls.Add(MakeHeader("RemoteApp Tray", "Version " & Application.ProductVersion))

        LoadValues()
        AddHandler StartToggle.CheckedChanged, Sub(s, e)
                                                   If Not Loading Then StartWithWindows = StartToggle.Checked
                                               End Sub
        AddHandler TaskbarToggle.CheckedChanged, Sub(s, e)
                                                     If Not Loading Then ShowOnTaskbar = TaskbarToggle.Checked
                                                 End Sub
        AddHandler ClassicToggle.CheckedChanged, Sub(s, e) ApplyClassic()
    End Sub

    Private Sub LoadValues()
        Loading = True
        StartToggle.Checked = StartWithWindows
        TaskbarToggle.Checked = ShowOnTaskbar
        ClassicToggle.Checked = ClassicConnectionDialog
        FolderBox.Text = AppsFolder
        Loading = False
    End Sub

    Private Sub ApplyClassic()
        If Loading Then Return
        SetClassicConnectionDialog(ClassicToggle.Checked)
        LoadValues() ' shows the real state, e.g. when the administrator prompt was cancelled
    End Sub

    Private Sub ChooseFolder()
        Using d As New FolderBrowserDialog With {.SelectedPath = AppsFolder, .Description = "Folder with the .rdp files"}
            If d.ShowDialog(Me) = DialogResult.OK Then
                AppsFolder = d.SelectedPath
                LoadValues()
            End If
        End Using
    End Sub

End Class
