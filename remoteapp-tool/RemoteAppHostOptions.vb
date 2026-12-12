Imports System.Drawing
Imports System.Windows.Forms
Imports Microsoft.Win32

''' <summary>
''' Settings of this computer as a RemoteApp host: allow list, session timeouts
''' and the device redirection policy (which overrides what the .rdp files ask for).
''' </summary>
Public Class RemoteAppHostOptions
    Inherits Form

    Private Const AllowListKey As String = "SOFTWARE\Microsoft\Windows NT\CurrentVersion\Terminal Server\TSAppAllowList"
    Private Const PolicyKeyPath As String = "SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services"
    Private Const TerminalServerKey As String = "SYSTEM\CurrentControlSet\Control\Terminal Server"

    ' Redirection policies: registry value (1 = blocked, 0 = allowed, missing = not configured), title, description
    Private ReadOnly RedirectionPolicies As String(,) = {
        {"fDisableClip", "Clipboard", "Copy and paste between client and remote apps."},
        {"fDisableCdm", "Drives", "Client drives in the remote session."},
        {"fDisableCpm", "Printers", "Client printers in the remote session."},
        {"fDisableCcm", "Serial (COM) ports", "Client COM ports in the remote session."},
        {"fDisableCam", "Audio and video playback", "Sound of the remote apps played on the client."},
        {"fDisableAudioCapture", "Audio recording", "Client microphone in the remote session."},
        {"fDisablePNPRedir", "Plug and Play devices", "Supported client devices in the remote session."}
    }

    ' Timeout choices in milliseconds (0 = never)
    Private ReadOnly TimeoutChoices As New List(Of KeyValuePair(Of Integer, String)) From {
        New KeyValuePair(Of Integer, String)(-1, "Not configured"),
        New KeyValuePair(Of Integer, String)(0, "Never"),
        New KeyValuePair(Of Integer, String)(60000, "1 minute"),
        New KeyValuePair(Of Integer, String)(300000, "5 minutes"),
        New KeyValuePair(Of Integer, String)(600000, "10 minutes"),
        New KeyValuePair(Of Integer, String)(900000, "15 minutes"),
        New KeyValuePair(Of Integer, String)(1800000, "30 minutes"),
        New KeyValuePair(Of Integer, String)(3600000, "1 hour"),
        New KeyValuePair(Of Integer, String)(7200000, "2 hours"),
        New KeyValuePair(Of Integer, String)(10800000, "3 hours"),
        New KeyValuePair(Of Integer, String)(21600000, "6 hours"),
        New KeyValuePair(Of Integer, String)(28800000, "8 hours"),
        New KeyValuePair(Of Integer, String)(43200000, "12 hours"),
        New KeyValuePair(Of Integer, String)(86400000, "1 day"),
        New KeyValuePair(Of Integer, String)(172800000, "2 days")
    }

    Private DisableAllowListToggle As CheckBox
    Private AllowUnlistedToggle As CheckBox
    Private DisconnectedCombo As ComboBox
    Private IdleCombo As ComboBox
    Private LogoffToggle As CheckBox
    Private SingleSessionToggle As CheckBox
    Private ReadOnly PolicyCombos As New Dictionary(Of String, ComboBox)
    Private CardFlow As FlowLayoutPanel
    Private ScrollHost As Panel

    Public Sub New()
        BuildUi()
    End Sub

    Private Sub BuildUi()
        Text = "Host Options"
        Font = UiFont(9)
        BackColor = WindowBack
        StartPosition = FormStartPosition.CenterParent
        ClientSize = New Size(760, 640)
        MinimumSize = New Size(640, 480)
        MinimizeBox = False
        MaximizeBox = False
        ShowInTaskbar = False

        Dim footer As New Panel With {.Dock = DockStyle.Bottom, .Height = 60, .BackColor = WindowBack, .Padding = New Padding(24, 14, 24, 14)}
        Dim buttons As New FlowLayoutPanel With {.Dock = DockStyle.Right, .Width = 260, .FlowDirection = FlowDirection.RightToLeft, .WrapContents = False}
        Dim saveButton = MakeButton("Save", True)
        Dim cancelButton = MakeButton("Cancel")
        buttons.Controls.Add(saveButton)
        buttons.Controls.Add(cancelButton)
        footer.Controls.Add(buttons)
        AcceptButton = saveButton
        Me.CancelButton = cancelButton
        AddHandler saveButton.Click, Sub(s, e)
                                         SaveValues()
                                         Close()
                                     End Sub
        AddHandler cancelButton.Click, Sub(s, e) Close()

        ScrollHost = New Panel With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = WindowBack, .Padding = New Padding(24, 0, 24, 16)}
        CardFlow = New FlowLayoutPanel With {
            .FlowDirection = FlowDirection.TopDown,
            .WrapContents = False,
            .AutoSize = True,
            .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .BackColor = WindowBack,
            .Location = New Point(24, 0)
        }
        ScrollHost.Controls.Add(CardFlow)
        AddHandler ScrollHost.Resize, Sub(s, e) ResizeCards()

        ' RemoteApp
        CardFlow.Controls.Add(MakeSectionHeader("RemoteApp"))
        DisableAllowListToggle = MakeToggle()
        CardFlow.Controls.Add(MakeSettingCard("Allow any program", "Any program can be started as a RemoteApp, not only the published ones. Not recommended.", DisableAllowListToggle))
        AllowUnlistedToggle = MakeToggle()
        CardFlow.Controls.Add(MakeSettingCard("Allow unlisted programs (policy)", "Same as above, set through the Group Policy registry key.", AllowUnlistedToggle))

        ' Sessions
        CardFlow.Controls.Add(MakeSectionHeader("Sessions"))
        DisconnectedCombo = MakeTimeoutCombo()
        CardFlow.Controls.Add(MakeSettingCard("End disconnected sessions after", "A session is disconnected when all remote apps are closed or the connection drops.", DisconnectedCombo))
        IdleCombo = MakeTimeoutCombo()
        CardFlow.Controls.Add(MakeSettingCard("Disconnect idle sessions after", "Time without keyboard or mouse input.", IdleCombo))
        LogoffToggle = MakeToggle()
        CardFlow.Controls.Add(MakeSettingCard("Log off when a time limit is reached", "Ends the session instead of disconnecting it. Unsaved work in the remote apps is lost.", LogoffToggle))
        SingleSessionToggle = MakeToggle()
        CardFlow.Controls.Add(MakeSettingCard("One session per user", "An RDP or RemoteApp connection of the same user takes over the existing session, including the console session.", SingleSessionToggle))

        ' Redirection policy
        CardFlow.Controls.Add(MakeSectionHeader("Device redirection"))
        Dim info As New Label With {
            .Text = "Policy on this host. It overrides the settings in the .rdp files: a blocked device is not available even if the .rdp file asks for it. ""Not configured"" leaves the decision to the .rdp file.",
            .ForeColor = TextSecondary,
            .Font = UiFont(9),
            .AutoSize = False,
            .Height = 40,
            .Margin = New Padding(0, 0, 0, 6)
        }
        CardFlow.Controls.Add(info)
        For r = 0 To RedirectionPolicies.GetLength(0) - 1
            Dim combo As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .FlatStyle = FlatStyle.Flat}
            combo.Items.AddRange({"Not configured", "Allowed", "Blocked"})
            PolicyCombos(RedirectionPolicies(r, 0)) = combo
            CardFlow.Controls.Add(MakeSettingCard(RedirectionPolicies(r, 1), RedirectionPolicies(r, 2), combo))
        Next

        Controls.Add(ScrollHost)
        Controls.Add(footer)
        Controls.Add(MakeHeader("Host options", "Settings of this computer (" & Environment.MachineName & ") as a RemoteApp host."))
    End Sub

    Private Function MakeTimeoutCombo() As ComboBox
        Dim combo As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .FlatStyle = FlatStyle.Flat}
        For Each c In TimeoutChoices
            combo.Items.Add(c.Value)
        Next
        combo.Tag = New List(Of Integer)(TimeoutChoices.Select(Function(c) c.Key))
        Return combo
    End Function

    Private Sub SetTimeout(combo As ComboBox, value As Integer)
        Dim keys = CType(combo.Tag, List(Of Integer))
        Dim index = keys.IndexOf(value)
        If index < 0 Then
            ' A value set elsewhere that is not in the list
            keys.Add(value)
            combo.Items.Add("Custom: " & FormatMs(value))
            index = keys.Count - 1
        End If
        combo.SelectedIndex = index
    End Sub

    Private Function GetTimeout(combo As ComboBox) As Integer
        Return CType(combo.Tag, List(Of Integer))(combo.SelectedIndex)
    End Function

    Private Shared Function FormatMs(ms As Integer) As String
        Dim t = TimeSpan.FromMilliseconds(ms)
        If t.TotalHours >= 1 Then Return Math.Round(t.TotalHours, 1) & " hours"
        If t.TotalMinutes >= 1 Then Return Math.Round(t.TotalMinutes, 1) & " minutes"
        Return Math.Round(t.TotalSeconds) & " seconds"
    End Function

    Private Sub ResizeCards()
        Dim w = ScrollHost.ClientSize.Width - ScrollHost.Padding.Horizontal
        If w < 300 Then w = 300
        For Each c As Control In CardFlow.Controls
            c.Width = w
        Next
    End Sub

    ''' <summary>Loads the current values from the registry.</summary>
    Public Sub SetValues()
        Dim allowList = Registry.LocalMachine.OpenSubKey(AllowListKey, False)
        DisableAllowListToggle.Checked = allowList IsNot Nothing AndAlso Val(allowList.GetValue("fDisabledAllowList", 0)) = 1

        Dim policy = Registry.LocalMachine.OpenSubKey(PolicyKeyPath, False)
        Dim readPolicy = Function(name As String) As Integer
                             If policy Is Nothing Then Return -1
                             Dim v = policy.GetValue(name, Nothing)
                             If v Is Nothing Then Return -1
                             Return CInt(Val(v))
                         End Function

        AllowUnlistedToggle.Checked = readPolicy("fAllowUnlistedRemotePrograms") = 1
        SetTimeout(DisconnectedCombo, readPolicy("MaxDisconnectionTime"))
        SetTimeout(IdleCombo, readPolicy("MaxIdleTime"))
        LogoffToggle.Checked = readPolicy("fResetBroken") = 1

        ' Missing value: Windows default is one session per user
        Dim terminalServer = Registry.LocalMachine.OpenSubKey(TerminalServerKey, False)
        SingleSessionToggle.Checked = terminalServer Is Nothing OrElse Convert.ToInt32(terminalServer.GetValue("fSingleSessionPerUser", 1)) = 1

        For Each policyName In PolicyCombos.Keys
            Select Case readPolicy(policyName)
                Case -1 : PolicyCombos(policyName).SelectedIndex = 0
                Case 0 : PolicyCombos(policyName).SelectedIndex = 1
                Case Else : PolicyCombos(policyName).SelectedIndex = 2
            End Select
        Next

        ResizeCards()
    End Sub

    Private Sub SaveValues()
        Try
            Using allowList = Registry.LocalMachine.CreateSubKey(AllowListKey)
                allowList.SetValue("fDisabledAllowList", If(DisableAllowListToggle.Checked, 1, 0), RegistryValueKind.DWord)
            End Using

            Using terminalServer = Registry.LocalMachine.CreateSubKey(TerminalServerKey)
                terminalServer.SetValue("fSingleSessionPerUser", If(SingleSessionToggle.Checked, 1, 0), RegistryValueKind.DWord)
            End Using

            Using policy = Registry.LocalMachine.CreateSubKey(PolicyKeyPath)
                Dim writePolicy = Sub(name As String, value As Integer)
                                      If value < 0 Then
                                          policy.DeleteValue(name, False)
                                      Else
                                          policy.SetValue(name, value, RegistryValueKind.DWord)
                                      End If
                                  End Sub

                writePolicy("fAllowUnlistedRemotePrograms", If(AllowUnlistedToggle.Checked, 1, -1))
                writePolicy("MaxDisconnectionTime", GetTimeout(DisconnectedCombo))
                writePolicy("MaxIdleTime", GetTimeout(IdleCombo))
                writePolicy("fResetBroken", If(LogoffToggle.Checked, 1, -1))

                For Each policyName In PolicyCombos.Keys
                    Select Case PolicyCombos(policyName).SelectedIndex
                        Case 1 : writePolicy(policyName, 0)
                        Case 2 : writePolicy(policyName, 1)
                        Case Else : writePolicy(policyName, -1)
                    End Select
                Next
            End Using
        Catch ex As Exception
            MessageBox.Show("The host options could not be saved:" & vbCrLf & vbCrLf & ex.Message, "Host Options", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

End Class
