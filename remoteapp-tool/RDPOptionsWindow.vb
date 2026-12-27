Imports System.Drawing
Imports System.Windows.Forms

''' <summary>
''' Editor for the extra settings written to the .rdp file.
''' Only settings that have an effect on RemoteApp connections are listed.
''' Settings are grouped by category, each shown as a card with a suitable control.
''' Only values that differ from the RDP default are written to the file.
''' </summary>
Public Class RDPOptionsWindow
    Inherits Form

    Private Enum EditorKind
        Toggle
        Choice
        EditableChoice
        Text
        Number
    End Enum

    Private Class RdpOption
        Public RdpName As String
        Public Type As String
        Public DefaultValue As String
        Public Category As String
        Public Title As String
        Public Description As String
        Public Kind As EditorKind
        Public Choices As New List(Of KeyValuePair(Of String, String)) ' value, label
        Public HostPolicy As Boolean

        Public ReadOnly Property Key As String
            Get
                Return RdpName.Replace(" ", "_")
            End Get
        End Property
    End Class


    ' Recommended options used by "Recommended" and by the Reset button of the client connection window.
    ' Format: key, rdp name, type, value
    Public RecommendedDefaultOptions As String(,) = RdpOptionsStore.Recommended()

    Private ReadOnly Options As New List(Of RdpOption)
    Private ReadOnly Values As New Dictionary(Of String, String)
    Private ReadOnly Editors As New Dictionary(Of String, Control)
    Private ReadOnly Cards As New Dictionary(Of String, Card)
    Private ReadOnly Categories As String() = {"Display", "Redirection", "Audio", "Session", "Sign-in and security", "Performance"}

    Private NavList As ListBox
    Private SearchBox As TextBox
    Private CardFlow As FlowLayoutPanel
    Private ScrollHost As Panel
    Private EmptyLabel As Label
    Private Loading As Boolean
    Private Saved As Boolean

    Public Sub New()
        DefineOptions()
        BuildUi()
    End Sub

#Region "Option definitions"

    Private Sub Add(category As String, rdpName As String, type As String, defaultValue As String, kind As EditorKind, title As String, description As String, Optional choices As String = "", Optional hostPolicy As Boolean = False)
        Dim o As New RdpOption With {
            .Category = category, .RdpName = rdpName, .Type = type, .DefaultValue = defaultValue,
            .Kind = kind, .Title = title, .Description = description, .HostPolicy = hostPolicy
        }
        ' choices format: "value=Label;value=Label" (a part without "=" uses the value as label)
        If choices <> "" Then
            For Each part In choices.Split(";"c)
                Dim i = part.IndexOf("="c)
                If i < 0 Then
                    o.Choices.Add(New KeyValuePair(Of String, String)(part, part))
                Else
                    o.Choices.Add(New KeyValuePair(Of String, String)(part.Substring(0, i), part.Substring(i + 1)))
                End If
            Next
        End If
        Options.Add(o)
    End Sub

    ' Default values are those of the Microsoft documentation of .rdp files, where it lists the option.
    ' Where the options window shows another value, the option is in RdpOptionsStore.ExplicitRows
    ' and is always written to the file.
    Private Sub DefineOptions()
        Dim T = EditorKind.Toggle, C = EditorKind.Choice, E = EditorKind.EditableChoice, X = EditorKind.Text, N = EditorKind.Number

        ' Display
        Add("Display", "use multimon", "i", RdpOptionsStore.ExplicitDefault("use multimon"), T, "Use all monitors", "RemoteApp windows can be moved to and maximized on any local monitor.")
        Add("Display", "selectedmonitors", "s", "", X, "Selected monitors", "Comma separated display IDs (list them with mstsc /l). Empty uses all. Needs 'Use all monitors'.")
        Add("Display", "maximizetocurrentdisplays", "i", "0", T, "Maximize to current monitor", "A maximized window fills only the monitor it is on.")
        Add("Display", "dynamic resolution", "i", "1", T, "Dynamic resolution", "Remote resolution and scaling follow changes of the local displays.")
        Add("Display", "desktopscalefactor", "i", "", C, "Scale factor", "Scaling of the remote session. Default follows the local display.",
            "=Default;100=100%;125=125%;150=150%;175=175%;200=200%;250=250%;300=300%;400=400%;500=500%")
        Add("Display", "session bpp", "i", "32", C, "Color depth", "", "15=15 bit;16=16 bit;24=24 bit;32=32 bit")
        Add("Display", "allow font smoothing", "i", "0", T, "Font smoothing", "Smoother (ClearType) text in remote windows.")

        ' Redirection
        Add("Redirection", "redirectclipboard", "i", RdpOptionsStore.ExplicitDefault("redirectclipboard"), T, "Clipboard", "Copy and paste between this computer and the remote apps.", hostPolicy:=True)
        Add("Redirection", "drivestoredirect", "s", "", E, "Drives", "Empty: none.  *: all drives.  DynamicDrives: drives connected later.  Or a list such as C:;D:", ";*=*;DynamicDrives=DynamicDrives", True)
        Add("Redirection", "redirectprinters", "i", RdpOptionsStore.ExplicitDefault("redirectprinters"), T, "Printers", "Local printers are available in the remote apps.", hostPolicy:=True)
        Add("Redirection", "redirectcomports", "i", RdpOptionsStore.ExplicitDefault("redirectcomports"), T, "Serial (COM) ports", "Local COM ports are available on the host.", hostPolicy:=True)
        Add("Redirection", "redirectsmartcards", "i", "1", T, "Smart cards", "")
        Add("Redirection", "redirectwebauthn", "i", "1", T, "WebAuthn", "Windows Hello and security keys in the remote session.")
        Add("Redirection", "redirectlocation", "i", "0", T, "Location", "Shares the location of this computer with the host.")
        Add("Redirection", "devicestoredirect", "s", RdpOptionsStore.ExplicitDefault("devicestoredirect"), E, "Plug and Play devices", "Empty: none.  *: all.  DynamicDevices: devices connected later.  Or hardware IDs.", ";*=*;DynamicDevices=DynamicDevices", True)
        Add("Redirection", "usbdevicestoredirect", "s", "", E, "USB devices", "Empty: none.  *: all supported USB devices.  Or device instance paths.", ";*=*", True)
        Add("Redirection", "camerastoredirect", "s", "", E, "Cameras", "Empty: none.  *: all cameras.  Or a list of camera IDs.", ";*=*")
        Add("Redirection", "encode redirected video capture", "i", "1", T, "Encode camera video", "Compresses redirected camera video before sending it.")
        Add("Redirection", "redirected video capture encoding quality", "i", "0", C, "Camera video quality", "", "0=High compression;1=Medium compression;2=Low compression (best quality)")

        ' Audio
        Add("Audio", "audiomode", "i", "0", C, "Sound playback", "Where the sound of the remote apps is played.", "0=On this computer;1=On the remote computer;2=Do not play", True)
        Add("Audio", "audiocapturemode", "i", "0", T, "Microphone", "Sends the local microphone to the remote apps.", hostPolicy:=True)
        Add("Audio", "audioqualitymode", "i", "0", C, "Audio quality", "", "0=Adjust to bandwidth;1=Medium;2=Uncompressed")

        ' Session
        Add("Session", "disableconnectionsharing", "i", "0", T, "Separate session", "Starts a new session for this app. When off, the app joins an open session to the same host and the settings in this file are ignored until all remote apps are closed.")
        Add("Session", "autoreconnection enabled", "i", "1", T, "Reconnect automatically", "Reconnects when the connection drops, for example after the VM resumes.")
        Add("Session", "autoreconnect max retries", "i", "20", N, "Reconnect attempts", "Maximum number of reconnect attempts (up to 200).")
        Add("Session", "remoteapplicationcmdline", "s", "", X, "Command line arguments", "Passed to the app. The app must allow command line arguments.")
        Add("Session", "shell working directory", "s", "", X, "Working directory", "Folder on the host the app starts in.")
        Add("Session", "remoteapplicationexpandworkingdir", "i", "1", T, "Expand working directory on host", "Environment variables in the working directory are expanded on the host.")
        Add("Session", "keyboardhook", "i", "2", C, "Windows key combinations", "Where shortcuts such as Alt+Tab are applied. For a remote app use 'On this computer' or 'In the remote app'; the other two apply to a full desktop.", "0=On this computer;3=In the remote app when it has focus;1=Remote desktop when it has focus;2=Remote desktop in full screen only")
        Add("Session", "disableremoteappcapscheck", "i", "0", T, "Skip RemoteApp capability check", "Needed for Windows 7 hosts.")

        ' Sign-in and security
        Add("Sign-in and security", "username", "s", "", X, "User name", "")
        Add("Sign-in and security", "domain", "s", "", X, "Domain", "")
        Add("Sign-in and security", "prompt for credentials", "i", "0", T, "Always ask for credentials", "")
        Add("Sign-in and security", "promptcredentialonce", "i", "1", T, "Ask for credentials once", "Reuse the gateway credentials for the host.")
        Add("Sign-in and security", "public mode", "i", "0", T, "Public mode", "Does not store credentials or cache on this computer.")
        Add("Sign-in and security", "authentication level", "i", "3", C, "Server authentication", "What happens when the host identity cannot be verified.", "0=Connect without warning;1=Do not connect;2=Warn me;3=Not required")
        Add("Sign-in and security", "enablecredsspsupport", "i", "1", T, "Network Level Authentication (CredSSP)", "")
        Add("Sign-in and security", "negotiate security layer", "i", "1", T, "Negotiate security layer", "Off uses the older RDP security layer.")
        Add("Sign-in and security", "enablerdsaadauth", "i", "0", T, "Microsoft Entra ID sign-in", "")
        Add("Sign-in and security", "targetisaadjoined", "i", "0", T, "Host is Entra ID joined (legacy)", "Replaced by Microsoft Entra ID sign-in.")
        Add("Sign-in and security", "kdcproxyname", "s", "", X, "KDC proxy", "Fully qualified name of a KDC proxy.")
        Add("Sign-in and security", "gatewaycredentialssource", "i", "4", C, "Gateway sign-in method", "",
            "0=Password (NTLM);1=Smart card;2=Current Windows user;3=Ask, basic authentication;4=Let me choose later;5=Cookie")

        ' Performance
        Add("Performance", "connection type", "i", "2", C, "Connection type", "Preset for the performance settings.",
            "1=Modem;2=Low-speed broadband;3=Satellite;4=High-speed broadband;5=WAN;6=LAN;7=Detect automatically")
        Add("Performance", "bandwidthautodetect", "i", "1", T, "Detect bandwidth", "")
        Add("Performance", "networkautodetect", "i", "1", T, "Detect network type", "")
        Add("Performance", "compression", "i", "1", T, "Compression", "")
        Add("Performance", "bitmapcachepersistenable", "i", "1", T, "Persistent bitmap cache", "Caches images on disk to speed up drawing.")
        Add("Performance", "bitmapcachesize", "i", "1500", N, "Bitmap cache size (KB)", "Memory cache size, up to 32000.")
        Add("Performance", "videoplaybackmode", "i", "1", T, "Optimized video playback", "")
        Add("Performance", "disable menu anims", "i", "1", T, "Disable menu animations", "")
        Add("Performance", "disable full window drag", "i", "1", T, "Outline only when dragging", "Shows only the window outline while moving it.")
        Add("Performance", "disable themes", "i", "0", T, "Disable themes", "")
        Add("Performance", "allow desktop composition", "i", "0", T, "Desktop composition", "Transparency and shadows in remote windows.")
    End Sub

#End Region

#Region "UI"

    Private Sub BuildUi()
        Text = "RDP Options"
        Font = UiFont(9)
        BackColor = WindowBack
        StartPosition = FormStartPosition.CenterParent
        ClientSize = New Size(Px(900), Px(620))
        MinimumSize = New Size(Px(760), Px(480))
        MinimizeBox = False
        ShowInTaskbar = False
        KeyPreview = True

        ' Footer
        Dim footer As New Panel With {.Dock = DockStyle.Bottom, .Height = Px(64), .BackColor = WindowBack, .Padding = New Padding(Px(24), Px(14), Px(24), Px(14))}
        Dim leftButtons As New FlowLayoutPanel With {.Dock = DockStyle.Left, .Width = Px(360), .FlowDirection = FlowDirection.LeftToRight, .WrapContents = False}
        Dim rightButtons As New FlowLayoutPanel With {.Dock = DockStyle.Right, .Width = Px(260), .FlowDirection = FlowDirection.RightToLeft, .WrapContents = False}
        Dim saveButton = MakeButton("Save", True)
        Dim cancelButton = MakeButton("Cancel")
        Dim recommendedButton = MakeButton("Recommended")
        Dim resetButton = MakeButton("Reset all")
        recommendedButton.Margin = New Padding(Px(0))
        rightButtons.Controls.Add(saveButton)
        rightButtons.Controls.Add(cancelButton)
        leftButtons.Controls.Add(recommendedButton)
        leftButtons.Controls.Add(resetButton)
        footer.Controls.Add(rightButtons)
        footer.Controls.Add(leftButtons)
        AcceptButton = saveButton
        Me.CancelButton = cancelButton

        AddHandler saveButton.Click, Sub(s, e)
                                         Saved = True
                                         Close()
                                     End Sub
        AddHandler cancelButton.Click, Sub(s, e) Close()
        AddHandler recommendedButton.Click, Sub(s, e)
                                                SetAllDefaults()
                                                ApplyRows(RecommendedDefaultOptions)
                                            End Sub
        AddHandler resetButton.Click, Sub(s, e) SetAllDefaults()

        ' Navigation
        Dim nav As New Panel With {.Dock = DockStyle.Left, .Width = Px(210), .BackColor = WindowBack, .Padding = New Padding(Px(16), Px(4), Px(8), Px(8))}
        SearchBox = New TextBox With {.Dock = DockStyle.Top, .Font = UiFont(10)}
        SetCue(SearchBox, "Search settings")
        NavList = New ListBox With {
            .Dock = DockStyle.Fill,
            .BorderStyle = BorderStyle.None,
            .BackColor = WindowBack,
            .DrawMode = DrawMode.OwnerDrawFixed,
            .ItemHeight = Px(34),
            .IntegralHeight = False
        }
        NavList.Items.Add("All settings")
        NavList.Items.Add("Changed")
        For Each c In Categories
            NavList.Items.Add(c)
        Next
        AddHandler NavList.DrawItem, AddressOf DrawNavItem
        AddHandler NavList.SelectedIndexChanged, Sub(s, e) ShowCards()
        AddHandler SearchBox.TextChanged, Sub(s, e) ShowCards()
        Dim spacer As New Panel With {.Dock = DockStyle.Top, .Height = Px(10)}
        nav.Controls.Add(NavList)
        nav.Controls.Add(spacer)
        nav.Controls.Add(SearchBox)

        ' Cards
        ScrollHost = New Panel With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = WindowBack, .Padding = New Padding(Px(8), Px(4), Px(24), Px(16))}
        CardFlow = New FlowLayoutPanel With {
            .FlowDirection = FlowDirection.TopDown,
            .WrapContents = False,
            .AutoSize = True,
            .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .BackColor = WindowBack,
            .Location = New Point(Px(8), Px(4))
        }
        EmptyLabel = New Label With {.Text = "No settings match.", .ForeColor = TextSecondary, .AutoSize = True, .Font = UiFont(10), .Margin = New Padding(Px(0), Px(16), Px(0), Px(0))}
        ScrollHost.Controls.Add(CardFlow)
        AddHandler ScrollHost.Resize, Sub(s, e) ResizeCards()

        Controls.Add(ScrollHost)
        Controls.Add(nav)
        Controls.Add(footer)
        Controls.Add(MakeHeader("RDP options", "Saved in the .rdp file. Only settings that differ from the default are written."))

        ' Build one card per option
        For Each o In Options
            Dim editor = CreateEditor(o)
            Editors(o.RdpName) = editor
            Cards(o.RdpName) = MakeSettingCard(o.Title, o.Description, editor)
            Values(o.RdpName) = o.DefaultValue
        Next

        NavList.SelectedIndex = 0
    End Sub

    Private Declare Unicode Function SendMessage Lib "user32.dll" Alias "SendMessageW" (hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As String) As IntPtr

    Private Sub SetCue(box As TextBox, cue As String)
        ' Placeholder text (EM_SETCUEBANNER); ignored where not supported
        AddHandler box.HandleCreated, Sub(s, e)
                                          Try
                                              SendMessage(box.Handle, &H1501, New IntPtr(1), cue)
                                          Catch
                                          End Try
                                      End Sub
    End Sub

    Private Sub DrawNavItem(sender As Object, e As DrawItemEventArgs)
        If e.Index < 0 Then Return
        Dim selected = (e.State And DrawItemState.Selected) = DrawItemState.Selected
        Dim rect = e.Bounds
        Using back As New SolidBrush(If(selected, Color.FromArgb(230, 230, 230), WindowBack))
            e.Graphics.FillRectangle(back, rect)
        End Using
        If selected Then
            Using bar As New SolidBrush(Accent)
                e.Graphics.FillRectangle(bar, rect.X, rect.Y + 9, 3, rect.Height - 18)
            End Using
        End If
        Dim label = NavList.Items(e.Index).ToString()
        If e.Index = 1 Then label &= " (" & ChangedCount() & ")"
        TextRenderer.DrawText(e.Graphics, label, UiFont(10), New Rectangle(rect.X + 12, rect.Y, rect.Width - 12, rect.Height), TextPrimary, TextFormatFlags.VerticalCenter Or TextFormatFlags.Left)
    End Sub

    Private Function CreateEditor(o As RdpOption) As Control
        Select Case o.Kind
            Case EditorKind.Toggle
                Dim cb = MakeToggle()
                AddHandler cb.CheckedChanged, Sub(s, e) SetValue(o, If(cb.Checked, "1", "0"))
                Return cb

            Case EditorKind.Choice
                Dim combo As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .FlatStyle = FlatStyle.Flat}
                For Each c In o.Choices
                    combo.Items.Add(c.Value)
                Next
                AddHandler combo.SelectedIndexChanged, Sub(s, e)
                                                           If combo.SelectedIndex >= 0 AndAlso combo.SelectedIndex < o.Choices.Count Then
                                                               SetValue(o, o.Choices(combo.SelectedIndex).Key)
                                                           End If
                                                       End Sub
                Return combo

            Case EditorKind.EditableChoice
                Dim combo As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDown, .FlatStyle = FlatStyle.Flat}
                For Each c In o.Choices
                    If c.Key <> "" Then combo.Items.Add(c.Key)
                Next
                AddHandler combo.TextChanged, Sub(s, e) SetValue(o, combo.Text.Trim())
                Return combo

            Case EditorKind.Number
                Dim tb As New TextBox With {.BorderStyle = BorderStyle.FixedSingle}
                AddHandler tb.KeyPress, Sub(s, e)
                                            If Not Char.IsDigit(e.KeyChar) AndAlso Not Char.IsControl(e.KeyChar) Then e.Handled = True
                                        End Sub
                AddHandler tb.TextChanged, Sub(s, e) SetValue(o, If(tb.Text.Trim() = "", o.DefaultValue, tb.Text.Trim()))
                Return tb

            Case Else
                Dim tb As New TextBox With {.BorderStyle = BorderStyle.FixedSingle}
                AddHandler tb.TextChanged, Sub(s, e) SetValue(o, tb.Text.Replace(vbCr, "").Replace(vbLf, ""))
                Return tb
        End Select
    End Function

    Private Sub SetValue(o As RdpOption, value As String)
        If Loading Then Return
        Values(o.RdpName) = value
        UpdateCardState(o)
        NavList.Invalidate()
    End Sub

    Private Sub UpdateCardState(o As RdpOption)
        Cards(o.RdpName).Modified = (Values(o.RdpName) <> o.DefaultValue)
    End Sub

    ''' <summary>Puts a value into the editor of an option without raising change events.</summary>
    Private Sub ShowValue(o As RdpOption)
        Dim value = Values(o.RdpName)
        Dim editor = Editors(o.RdpName)
        Loading = True
        Select Case o.Kind
            Case EditorKind.Toggle
                CType(editor, CheckBox).Checked = (value = "1")
            Case EditorKind.Choice
                Dim combo = CType(editor, ComboBox)
                Dim index = o.Choices.FindIndex(Function(c) c.Key = value)
                If index < 0 Then
                    ' Value not in the list (e.g. typed in an older version): keep it as a custom entry
                    o.Choices.Add(New KeyValuePair(Of String, String)(value, "Custom: " & value))
                    combo.Items.Add("Custom: " & value)
                    index = o.Choices.Count - 1
                End If
                combo.SelectedIndex = index
            Case Else
                editor.Text = value
        End Select
        Loading = False
        UpdateCardState(o)
    End Sub

    Private Function MatchesFilter(o As RdpOption) As Boolean
        Dim q = SearchBox.Text.Trim().ToLowerInvariant()
        If q <> "" Then
            Return o.Title.ToLowerInvariant().Contains(q) OrElse o.Description.ToLowerInvariant().Contains(q) OrElse o.RdpName.Contains(q)
        End If
        Select Case NavList.SelectedIndex
            Case 0 : Return True
            Case 1 : Return Values(o.RdpName) <> o.DefaultValue
            Case Else : Return o.Category = NavList.SelectedItem.ToString()
        End Select
    End Function

    Private Sub ShowCards()
        If NavList.SelectedIndex < 0 Then Return
        CardFlow.SuspendLayout()
        CardFlow.Controls.Clear()
        For Each category In Categories
            Dim first = True
            For Each o In Options.Where(Function(x) x.Category = category AndAlso MatchesFilter(x))
                If first Then
                    CardFlow.Controls.Add(MakeSectionHeader(category))
                    first = False
                End If
                CardFlow.Controls.Add(Cards(o.RdpName))
            Next
        Next
        If CardFlow.Controls.Count = 0 Then
            EmptyLabel.Text = If(NavList.SelectedIndex = 1 AndAlso SearchBox.Text.Trim() = "", "No changed settings. The .rdp file uses the defaults.", "No settings match.")
            CardFlow.Controls.Add(EmptyLabel)
        End If
        CardFlow.ResumeLayout()
        ResizeCards()
        ScrollHost.AutoScrollPosition = New Point(Px(0), Px(0))
    End Sub

    Private Sub ResizeCards()
        Dim w = ScrollHost.ClientSize.Width - ScrollHost.Padding.Horizontal
        If w < Px(300) Then w = Px(300)
        For Each c As Control In CardFlow.Controls
            If c IsNot EmptyLabel Then c.Width = w
        Next
    End Sub

#End Region

#Region "Values"

    Private Sub SetAllDefaults()
        For Each o In Options
            Values(o.RdpName) = o.DefaultValue
            ShowValue(o)
        Next
        NavList.Invalidate()
        ShowCards()
    End Sub

    ''' <summary>Applies rows in the format key, rdp name, type, value. Unknown options are ignored.</summary>
    Private Sub ApplyRows(rows As String(,))
        If rows Is Nothing OrElse rows.Length = 0 OrElse rows.GetLength(1) < 4 Then Return
        For r = 0 To rows.GetLength(0) - 1
            Dim name = rows(r, 1)
            Dim o = Options.Find(Function(x) x.RdpName = name)
            If o IsNot Nothing AndAlso rows(r, 3) IsNot Nothing Then
                Values(o.RdpName) = rows(r, 3)
                ShowValue(o)
            End If
        Next
        NavList.Invalidate()
        ShowCards()
    End Sub

    Private Function ChangedCount() As Integer
        Return Options.Where(Function(o) Values(o.RdpName) <> o.DefaultValue).Count()
    End Function

    Private Function ExportRows() As String(,)
        Dim changed = Options.Where(Function(o) Values(o.RdpName) <> o.DefaultValue).ToList()
        ' Zero rows when nothing changed, as the callers expect
        Dim rows(changed.Count - 1, 3) As String
        For i = 0 To changed.Count - 1
            rows(i, 0) = changed(i).Key
            rows(i, 1) = changed(i).RdpName
            rows(i, 2) = changed(i).Type
            rows(i, 3) = Values(changed(i).RdpName)
        Next
        Return rows
    End Function

    ''' <summary>
    ''' Opens the editor. Returns the changed options (key, rdp name, type, value),
    ''' or the original options if the window is cancelled.
    ''' </summary>
    Public Function EditAdditionalOptions(additionalOptions As String(,)) As String(,)
        Saved = False
        SetAllDefaults()
        ApplyRows(additionalOptions)
        NavList.SelectedIndex = If(ChangedCount() > 0, 1, 0)
        ShowDialog()
        Dim result = If(Saved, ExportRows(), additionalOptions)
        Dispose()
        Return result
    End Function

#End Region

End Class
