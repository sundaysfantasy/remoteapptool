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
    Private Const TermServiceParametersKey As String = "SYSTEM\CurrentControlSet\Services\TermService\Parameters"
    Private Const DefaultServiceDll As String = "%SystemRoot%\System32\termsrv.dll"
    Private Const UacKey As String = "SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System"
    Private Const LangBarKey As String = "Software\Microsoft\CTF\LangBar"
    Private Const WinStationsKey As String = "SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations"
    Private Const RdprrapStateKey As String = "SOFTWARE\rdprrap\Installer"
    Private Const RdprrapUrl As String = "https://github.com/kernalix7/rdprrap/releases"

    ' RemoteApp entry used by "Log off" in RemoteApp Tray (runs logoff.exe in the session)
    Public Const LogoffAppName As String = "RemoteAppToolLogoff"
    ' RemoteApp entry used by "File Explorer" in RemoteApp Tray
    Public Const ExplorerAppName As String = "RemoteAppToolExplorer"
    ' RemoteApp entry used by "Disconnect" in RemoteApp Tray (runs tsdiscon.exe in the session)
    Public Const DisconnectAppName As String = "RemoteAppToolDisconnect"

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
        New KeyValuePair(Of Integer, String)(30000, "30 seconds"),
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
    Private RemoteAppLogoffCombo As ComboBox
    Private FrameRateToggle As CheckBox
    Private HardwareGraphicsToggle As CheckBox
    Private FrameRateWasOn As Boolean
    Private PendingLabel As Label
    Private PreviousServiceDll As String = ""
    Private Loading As Boolean
    Private IdleCombo As ComboBox
    Private LogoffToggle As CheckBox
    Private SingleSessionToggle As CheckBox
    Private LogoffFromTrayToggle As CheckBox
    Private HideLangBarToggle As CheckBox
    Private UacToggle As CheckBox
    Private WrapperToggle As CheckBox
    Private WrapperStatusLabel As Label
    Private WrapperDll As String
    Private WrapperWasOn As Boolean
    Private ReadOnly SetPolicies As New List(Of String)
    Private PolicySection As FlowLayoutPanel
    Private PolicyLabel As Label
    Private ClearPolicyToggle As CheckBox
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
        ClientSize = New Size(Px(760), Px(640))
        MinimumSize = New Size(Px(640), Px(480))
        MinimizeBox = False
        MaximizeBox = False
        ShowInTaskbar = False

        Dim footer As New Panel With {.Dock = DockStyle.Bottom, .Height = Px(64), .BackColor = WindowBack, .Padding = New Padding(Px(24), Px(14), Px(24), Px(14))}
        Dim buttons As New FlowLayoutPanel With {.Dock = DockStyle.Right, .Width = Px(260), .FlowDirection = FlowDirection.RightToLeft, .WrapContents = False}
        Dim saveButton = MakeButton("Save", True)
        Dim cancelButton = MakeButton("Cancel")
        buttons.Controls.Add(saveButton)
        buttons.Controls.Add(cancelButton)
        footer.Controls.Add(buttons)
        Dim recommendedButton = MakeButton("Recommended")
        recommendedButton.Dock = DockStyle.Left
        AddHandler recommendedButton.Click, Sub(s, e) ApplyRecommended()
        footer.Controls.Add(recommendedButton)
        AcceptButton = saveButton
        Me.CancelButton = cancelButton
        AddHandler saveButton.Click, Sub(s, e)
                                         ' The window stays open when something could not be saved
                                         If SaveValues() Then Close()
                                     End Sub
        AddHandler cancelButton.Click, Sub(s, e) Close()

        ScrollHost = New Panel With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = WindowBack, .Padding = New Padding(Px(24), Px(0), Px(24), Px(16))}
        CardFlow = New FlowLayoutPanel With {
            .FlowDirection = FlowDirection.TopDown,
            .WrapContents = False,
            .AutoSize = True,
            .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .BackColor = WindowBack,
            .Location = New Point(Px(24), Px(0))
        }
        ScrollHost.Controls.Add(CardFlow)
        AddHandler ScrollHost.Resize, Sub(s, e) ResizeCards()

        ' RemoteApp
        BuildHealthSection()

        CardFlow.Controls.Add(MakeSectionHeader("RemoteApp"))
        DisableAllowListToggle = MakeToggle()
        CardFlow.Controls.Add(MakeSettingCard("Allow any program", "Any program can be started as a RemoteApp, not only the published ones.", DisableAllowListToggle))
        AllowUnlistedToggle = MakeToggle()
        CardFlow.Controls.Add(MakeSettingCard("Allow unlisted programs (policy)", "Same as above, set through the Group Policy registry key.", AllowUnlistedToggle))

        ' Sessions
        CardFlow.Controls.Add(MakeSectionHeader("Sessions"))
        PendingLabel = New Label With {.ForeColor = TextSecondary, .Font = UiFont(9), .AutoSize = False, .Height = Px(64), .Margin = New Padding(Px(0), Px(0), Px(0), Px(6)), .Visible = False}
        CardFlow.Controls.Add(PendingLabel)
        RemoteAppLogoffCombo = MakeTimeoutCombo()
        CardFlow.Controls.Add(MakeSettingCard("Log off RemoteApp sessions after", "Meant for sessions left without remote apps, but Windows also applied it to sessions cut off with apps open (tested with TIA Portal and cmd): they were logged off after this time and unsaved work was lost. Recommended: Not configured.", RemoteAppLogoffCombo))
        DisconnectedCombo = MakeTimeoutCombo()
        CardFlow.Controls.Add(MakeSettingCard("End disconnected sessions after", "Applies to every disconnected session: one left after its remote apps were closed, and one cut off with apps open (connection lost, host asleep). After this time the session is ended and unsaved work in it is lost. Not the console session.", DisconnectedCombo))
        IdleCombo = MakeTimeoutCombo()
        CardFlow.Controls.Add(MakeSettingCard("Disconnect idle sessions after", "Time without keyboard or mouse input.", IdleCombo))
        LogoffToggle = MakeToggle()
        CardFlow.Controls.Add(MakeSettingCard("Log off when a time limit is reached", "Ends the session instead of disconnecting it. Unsaved work in the remote apps is lost.", LogoffToggle))
        SingleSessionToggle = MakeToggle()
        CardFlow.Controls.Add(MakeSettingCard("One session per user", "An RDP or RemoteApp connection of the same user takes over the existing session, including the console session. On without the RDP wrapper, off with it.", SingleSessionToggle))

        LogoffFromTrayToggle = MakeToggle()
        CardFlow.Controls.Add(MakeSettingCard("RemoteApp Tray entries", "Publishes the hidden entries used by RemoteApp Tray on the host: File Explorer (explorer.exe) and Close session (logoff.exe).", LogoffFromTrayToggle))

        ' Multiple sessions
        CardFlow.Controls.Add(MakeSectionHeader("Multiple sessions (RDP Wrapper)"))
        WrapperStatusLabel = New Label With {.ForeColor = TextSecondary, .Font = UiFont(9), .AutoSize = False, .Height = Px(84), .Margin = New Padding(Px(0), Px(0), Px(0), Px(6))}
        CardFlow.Controls.Add(WrapperStatusLabel)
        WrapperToggle = MakeToggle()
        ' The wrapper and One session per user go together (off with the wrapper, on without it)
        AddHandler WrapperToggle.CheckedChanged, Sub(s, e)
                                                     If Not Loading Then SingleSessionToggle.Checked = HostRules.OneSessionRecommended(WrapperToggle.Checked)
                                                 End Sub
        CardFlow.Controls.Add(MakeSettingCard("Use RDP Wrapper", "Each RemoteApp connection and the console get their own session. Switches 'One session per user' off. Saving restarts the Remote Desktop service, which disconnects all remote sessions; if the service does not start with the wrapper, termsrv.dll is put back.", WrapperToggle))
        Dim getWrapper = MakeButton("Open rdprrap releases")
        getWrapper.Width = Px(220)
        AddHandler getWrapper.Click, Sub(s, e)
                                         Try
                                             Process.Start(RdprrapUrl)
                                         Catch
                                         End Try
                                     End Sub
        CardFlow.Controls.Add(MakeSettingCard("Install the wrapper", "rdprrap is the wrapper that winpodx installs. Download the release, then run as administrator: rdprrap-installer.exe install. To install a newer release over it: switch 'Use RDP Wrapper' off and save, run rdprrap-installer.exe install --force, then switch it on again.", getWrapper))

        ' Remote app windows
        CardFlow.Controls.Add(MakeSectionHeader("Remote app windows"))
        HardwareGraphicsToggle = MakeToggle()
        CardFlow.Controls.Add(MakeSettingCard("Use the graphics adapter in remote sessions", "Remote sessions draw with the graphics adapter of this computer instead of the Microsoft Basic Render Driver (policy 'Use hardware graphics adapters for all Remote Desktop Services sessions'). In a virtual machine it needs 3D acceleration turned on. Applies to new sessions.", HardwareGraphicsToggle))
        FrameRateToggle = MakeToggle()
        CardFlow.Controls.Add(MakeSettingCard("Up to 60 frames per second", "Raises the frame rate limit of remote sessions from 30 to 60 (DWMFRAMEINTERVAL). Applies after this computer restarts.", FrameRateToggle))
        UacToggle = MakeToggle()
        CardFlow.Controls.Add(MakeSettingCard("Show administrator prompts in remote apps", "UAC prompts appear on the normal desktop instead of the secure desktop, which is never shown on the client. Less protection against other programs clicking the prompt.", UacToggle))
        HideLangBarToggle = MakeToggle()
        CardFlow.Controls.Add(MakeSettingCard("Hide the language bar", "Keeps the language bar of this computer off the client screen. Applies to the current user (" & Environment.UserName & ") from the next session.", HideLangBarToggle))

        ' Redirection policy: only shown when one is set, since it overrides the RDP options of the .rdp files
        PolicySection = New FlowLayoutPanel With {.FlowDirection = FlowDirection.TopDown, .WrapContents = False, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Margin = New Padding(0), .Visible = False}
        PolicySection.Controls.Add(MakeSectionHeader("Device redirection policy"))
        PolicyLabel = New Label With {.ForeColor = TextSecondary, .Font = UiFont(9), .AutoSize = False, .Height = Px(60)}
        PolicySection.Controls.Add(PolicyLabel)
        ClearPolicyToggle = MakeToggle()
        PolicySection.Controls.Add(MakeSettingCard("Remove the redirection policy", "Clipboard, drives and the other devices are then set only by the RDP options of each .rdp file.", ClearPolicyToggle))
        CardFlow.Controls.Add(PolicySection)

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
        If w < Px(300) Then w = Px(300)
        For Each c As Control In CardFlow.Controls
            If c Is PolicySection Then
                For Each inner As Control In PolicySection.Controls
                    inner.Width = w
                Next
            Else
                c.Width = w
            End If
        Next
    End Sub

    ''' <summary>Loads the current values from the registry.</summary>
    Public Sub SetValues()
        Loading = True
        Try
            LoadValues()
        Finally
            Loading = False
        End Try
    End Sub

    Private Sub LoadValues()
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
        SetTimeout(RemoteAppLogoffCombo, readPolicy("RemoteAppLogoffTimeLimit"))
        SetTimeout(IdleCombo, readPolicy("MaxIdleTime"))
        LogoffToggle.Checked = readPolicy("fResetBroken") = 1
        HardwareGraphicsToggle.Checked = readPolicy("bEnumerateHWBeforeSW") = 1

        ' Log off entry
        Using appKey = Registry.LocalMachine.OpenSubKey(AllowListKey & "\Applications\" & ExplorerAppName, False)
            LogoffFromTrayToggle.Checked = appKey IsNot Nothing
        End Using

        ' UAC on the secure desktop (missing value: 1)
        Using uac = Registry.LocalMachine.OpenSubKey(UacKey, False)
            UacToggle.Checked = uac IsNot Nothing AndAlso Convert.ToInt32(uac.GetValue("PromptOnSecureDesktop", 1)) = 0
        End Using

        ' Language bar: ShowStatus 3 = hidden
        Using lang = Registry.CurrentUser.OpenSubKey(LangBarKey, False)
            HideLangBarToggle.Checked = lang IsNot Nothing AndAlso Convert.ToInt32(lang.GetValue("ShowStatus", 4)) = 3
        End Using

        LoadWrapperState()

        ' Missing value: Windows default is one session per user
        Dim terminalServer = Registry.LocalMachine.OpenSubKey(TerminalServerKey, False)
        SingleSessionToggle.Checked = terminalServer Is Nothing OrElse Convert.ToInt32(terminalServer.GetValue("fSingleSessionPerUser", 1)) = 1

        SetPolicies.Clear()
        For r = 0 To RedirectionPolicies.GetLength(0) - 1
            Select Case readPolicy(RedirectionPolicies(r, 0))
                Case 0 : SetPolicies.Add(RedirectionPolicies(r, 1) & ": allowed")
                Case Is > 0 : SetPolicies.Add(RedirectionPolicies(r, 1) & ": blocked")
            End Select
        Next
        PolicySection.Visible = SetPolicies.Count > 0
        PolicyLabel.Text = "A policy on this computer overrides the .rdp files for: " & String.Join(", ", SetPolicies) & "."
        ClearPolicyToggle.Checked = False

        Using winStations = Registry.LocalMachine.OpenSubKey(WinStationsKey, False)
            FrameRateWasOn = winStations IsNot Nothing AndAlso Convert.ToInt32(winStations.GetValue("DWMFRAMEINTERVAL", 0)) = HostRules.FrameInterval60Fps
        End Using
        FrameRateToggle.Checked = FrameRateWasOn

        ' First time on this computer: start from the recommended settings (written on Save)
        Dim pending As New List(Of String)
        Dim level = SavedLevel()
        If level < 1 Then
            ApplyRecommended()
        ElseIf level < HostRules.CurrentSavedLevel Then
            ' Settings recommended by earlier versions, replaced in the window; written on Save like any change
            If HostRules.LimitsNeedReplacing(level, GetTimeout(DisconnectedCombo), GetTimeout(RemoteAppLogoffCombo)) Then
                SetTimeout(RemoteAppLogoffCombo, HostRules.RecommendedRemoteAppLogoffMs)
                SetTimeout(DisconnectedCombo, HostRules.RecommendedDisconnectedMs)
                pending.Add("the 30 second limit is removed, because it also ended sessions cut off with apps open; disconnected sessions are kept 2 hours")
            End If
            If WrapperWasOn AndAlso SingleSessionToggle.Checked Then
                SingleSessionToggle.Checked = False
                pending.Add("'One session per user' is off, because the RDP wrapper is on")
            End If
        End If
        PendingLabel.Visible = pending.Count > 0
        PendingLabel.Text = "Changed here from what is saved on this computer, written when you press Save: " & String.Join("; ", pending) & "."

        RefreshHealth()

        ResizeCards()
    End Sub

    Private Function SaveValues() As Boolean
        Try
            Using allowList = Registry.LocalMachine.CreateSubKey(AllowListKey)
                allowList.SetValue("fDisabledAllowList", If(DisableAllowListToggle.Checked, 1, 0), RegistryValueKind.DWord)
            End Using

            SaveLogoffEntry(LogoffFromTrayToggle.Checked)

            Using uac = Registry.LocalMachine.CreateSubKey(UacKey)
                uac.SetValue("PromptOnSecureDesktop", If(UacToggle.Checked, 0, 1), RegistryValueKind.DWord)
            End Using

            Using lang = Registry.CurrentUser.CreateSubKey(LangBarKey)
                lang.SetValue("ShowStatus", If(HideLangBarToggle.Checked, 3, 4), RegistryValueKind.DWord)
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
                writePolicy("RemoteAppLogoffTimeLimit", GetTimeout(RemoteAppLogoffCombo))
                writePolicy("MaxIdleTime", GetTimeout(IdleCombo))
                writePolicy("fResetBroken", If(LogoffToggle.Checked, 1, -1))
                writePolicy("bEnumerateHWBeforeSW", If(HardwareGraphicsToggle.Checked, 1, -1))

                If ClearPolicyToggle.Checked Then
                    For r = 0 To RedirectionPolicies.GetLength(0) - 1
                        writePolicy(RedirectionPolicies(r, 0), -1)
                    Next
                End If
            End Using

            ' Only when the switch was changed, so a value set by hand stays
            If FrameRateToggle.Checked <> FrameRateWasOn Then
                Using winStations = Registry.LocalMachine.CreateSubKey(WinStationsKey)
                    If FrameRateToggle.Checked Then
                        winStations.SetValue("DWMFRAMEINTERVAL", HostRules.FrameInterval60Fps, RegistryValueKind.DWord)
                    Else
                        winStations.DeleteValue("DWMFRAMEINTERVAL", False)
                    End If
                End Using
                FrameRateWasOn = FrameRateToggle.Checked
            End If

            ' Marked as saved only after the settings were written
            Using toolKey = Registry.LocalMachine.CreateSubKey(ToolKeyPath)
                toolKey.SetValue("HostOptionsSaved", HostRules.CurrentSavedLevel, RegistryValueKind.DWord)
            End Using
        Catch ex As Exception
            MessageBox.Show("The host options could not be saved:" & vbCrLf & vbCrLf & ex.Message, "Host Options", MessageBoxButtons.OK, MessageBoxIcon.Error)
            Return False
        End Try

        Try
            If WrapperToggle.Checked <> WrapperWasOn AndAlso Not SaveWrapper(WrapperToggle.Checked) Then
                KeepSingleSessionWithWrapper()
                Return False
            End If
        Catch ex As Exception
            MessageBox.Show("The settings were saved, but the RDP wrapper could not be switched:" & vbCrLf & vbCrLf & ex.Message, "Host Options", MessageBoxButtons.OK, MessageBoxIcon.Error)
            KeepSingleSessionWithWrapper()
            Return False
        End Try
        Return True
    End Function

#Region "Health check"

    Private Class HealthRow
        Public Id As String
        Public Title As String
        ' What fixing the row changes, in plain words; shown when the change is offered
        Public ChangeText As String
        Public NeedsRestart As Boolean
        Public Card As Card
        Public Button As Button
        Public Fix As Action
        Public InApplyAll As Boolean
        Public Result As HostHealth.HealthResult
    End Class

    Private ReadOnly HealthRows As New List(Of HealthRow)
    Private SlowHealth As HostSystem.SlowChecks
    Private SlowHealthRun As Integer
    Private SlowHealthWaiting As HostSystem.SlowChecks
    ' What the button of the Windows version row does: 0 = nothing, 1 = keep the version, 2 = release it
    Private PinAction As Integer
    ' True while the state is read for the changes offered at start: the slow checks are handed in
    Private SkipSlowHealth As Boolean

    Private Sub BuildHealthSection()
        CardFlow.Controls.Add(MakeSectionHeader("Health check"))
        Dim applyAll = MakeButton("Apply all", True)
        AddHandler applyAll.Click, Sub(s, e) ApplyAllRecommended()
        CardFlow.Controls.Add(MakeSettingCard("Apply everything recommended", "Saves the recommended settings of this window and fixes the rows below. The RDP wrapper and the Windows version are left as they are. A row is fixed at once; the switches further down are written when you press Save.", applyAll))

        AddHealthRow("rdp", "Remote Desktop", "Allow Remote Desktop connections to this computer. Without it no remote app can start.",
                     Sub() SetTerminalServerValue("fDenyTSConnections", 0))
        AddHealthRow("entries", "RemoteApp Tray entries", "Let any program of this computer be started as a remote app ('Allow any program'), and add the entries for File Explorer and Close session. RemoteApp Tray needs them for the apps you add from it.",
                     Sub()
                         Using allowList = Registry.LocalMachine.CreateSubKey(AllowListKey)
                             allowList.SetValue("fDisabledAllowList", 1, RegistryValueKind.DWord)
                         End Using
                         SaveLogoffEntry(True)
                     End Sub)
        AddHealthRow("guest", "RemoteApp Guest service", "Install a small Windows service that starts with this computer and tells RemoteApp Tray which programs are here and what state the computer is in. It only reads. It listens on one network port, opened in the firewall for this service alone; RemoteApp Tray must sign in to it with the user and password of this computer.",
                     Sub() HostSystem.InstallGuestService(GuestExePath()))
        AddHealthRow("wrapper", "RDP wrapper", "", Nothing, inApplyAll:=False)
        AddHealthRow("session", "One session per user", "Set 'One session per user' the way that fits the RDP wrapper: off with it, on without it.",
                     Sub() SetTerminalServerValue("fSingleSessionPerUser", If(HostRules.OneSessionRecommended(WrapperWasOn), 1, 0)))
        AddHealthRow("limits", "Session time limits", "Keep a disconnected session for 2 hours, then end it, and remove the separate RemoteApp limit. A session cut off with apps open can be reconnected to for 2 hours; an empty one does not stay forever.",
                     Sub()
                         Using policy = Registry.LocalMachine.CreateSubKey(PolicyKeyPath)
                             policy.SetValue("MaxDisconnectionTime", HostRules.RecommendedDisconnectedMs, RegistryValueKind.DWord)
                             policy.DeleteValue("RemoteAppLogoffTimeLimit", False)
                         End Using
                     End Sub)
        AddHealthRow("graphics", "Graphics adapter in remote sessions", "Let remote apps draw with the graphics adapter of this computer instead of the slower software renderer. Applies to sessions started afterwards.",
                     Sub()
                         Using policy = Registry.LocalMachine.CreateSubKey(PolicyKeyPath)
                             policy.SetValue("bEnumerateHWBeforeSW", 1, RegistryValueKind.DWord)
                         End Using
                     End Sub)
        AddHealthRow("uac", "Administrator prompts", "Show administrator prompts (UAC) on the normal desktop, so they are visible in remote apps. Otherwise the prompt stays invisible and the app seems to hang.",
                     Sub()
                         Using uac = Registry.LocalMachine.CreateSubKey(UacKey)
                             uac.SetValue("PromptOnSecureDesktop", 0, RegistryValueKind.DWord)
                         End Using
                     End Sub)
        AddHealthRow("langbar", "Language bar", "Hide the language bar of this computer, so it does not appear on the screen of the host.",
                     Sub()
                         Using lang = Registry.CurrentUser.CreateSubKey(LangBarKey)
                             lang.SetValue("ShowStatus", 3, RegistryValueKind.DWord)
                         End Using
                     End Sub)
        AddHealthRow("recovery", "Remote Desktop service recovery", "Have Windows restart the Remote Desktop service by itself if it stops unexpectedly.",
                     Sub() HostSystem.SetServiceRecovery())
        AddHealthRow("sleep", "Sleep and hibernation", "Stop this computer from going to sleep or hibernating by itself; remote apps are cut off when it does.",
                     Sub() HostSystem.NeverSleep())
        AddHealthRow("nic", "Network adapter power saving", "Stop Windows from turning off the network adapter to save power; the connection drops when it does. Takes effect after Windows is restarted.",
                     Sub() HostSystem.DisableNetworkPowerSaving(), needsRestart:=True)
        AddHealthRow("defender", "Microsoft Defender and the RDP wrapper", "Tell Microsoft Defender not to scan the folder of the RDP wrapper, so it does not remove the wrapper files.",
                     Sub()
                         If WrapperDll IsNot Nothing Then HostSystem.AddDefenderExclusion(IO.Path.GetDirectoryName(WrapperDll))
                     End Sub)
        AddHealthRow("pin", "Windows version", "", Sub()
                                                       Dim version = HostSystem.ReadWindowsVersion()
                                                       If version.TargetEnabled Then HostSystem.UnpinWindowsVersion() Else HostSystem.PinWindowsVersion(version)
                                                   End Sub, inApplyAll:=False)
    End Sub

    Private Sub SetTerminalServerValue(name As String, value As Integer)
        Using terminalServer = Registry.LocalMachine.CreateSubKey(TerminalServerKey)
            terminalServer.SetValue(name, value, RegistryValueKind.DWord)
        End Using
    End Sub

    Private Sub AddHealthRow(id As String, title As String, changeText As String, fix As Action, Optional inApplyAll As Boolean = True, Optional needsRestart As Boolean = False)
        Dim row As New HealthRow With {.Id = id, .Title = title, .ChangeText = changeText, .Fix = fix, .InApplyAll = inApplyAll, .NeedsRestart = needsRestart}
        row.Button = MakeButton("...")
        row.Button.Enabled = False
        row.Card = MakeSettingCard(title, "Checking...", row.Button)
        row.Button.Width = Px(120)
        AddHandler row.Button.Click, Sub(s, e) RunFix(row)
        HealthRows.Add(row)
        CardFlow.Controls.Add(row.Card)
    End Sub

#Region "Changes offered when RemoteApp Tool starts"

    Private Const DeclinedValue As String = "DeclinedChanges"

    ''' <summary>The rows the user unticked before; they are not offered again by themselves.</summary>
    Public Shared Function ReadDeclined() As List(Of String)
        Try
            Using key = Registry.LocalMachine.OpenSubKey(ToolKeyPath, False)
                If key IsNot Nothing Then
                    Dim value = TryCast(key.GetValue(DeclinedValue), String())
                    If value IsNot Nothing Then Return New List(Of String)(value)
                End If
            End Using
        Catch
        End Try
        Return New List(Of String)
    End Function

    Private Shared Sub WriteDeclined(ids As IEnumerable(Of String))
        Using key = Registry.LocalMachine.CreateSubKey(ToolKeyPath)
            key.SetValue(DeclinedValue, ids.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), RegistryValueKind.MultiString)
        End Using
    End Sub

    Private Shared Sub SetDeclined(id As String, declined As Boolean)
        Try
            Dim list = ReadDeclined()
            list.RemoveAll(Function(x) String.Equals(x, id, StringComparison.OrdinalIgnoreCase))
            If declined Then list.Add(id)
            WriteDeclined(list)
        Catch
        End Try
    End Sub

    ''' <summary>
    ''' Reads the state of this computer and returns the changes to offer: every row that needs
    ''' attention and can be fixed. Rows refused before come unticked. The list is empty when
    ''' nothing new needs a decision. slow = the two checks read with PowerShell.
    ''' </summary>
    Friend Function PendingChanges(slow As HostSystem.SlowChecks) As List(Of PendingChange)
        SkipSlowHealth = True
        Try
            SetValues()
        Finally
            SkipSlowHealth = False
        End Try
        ShowSlowHealth(slow)
        Dim declined = ReadDeclined()
        Dim attention = HealthRows.Where(Function(r) r.Fix IsNot Nothing AndAlso r.InApplyAll AndAlso r.Result IsNot Nothing AndAlso r.Result.State = HostHealth.HealthState.Attention).ToList()
        Dim result As New List(Of PendingChange)
        If HostHealth.RowsToOffer(attention.Select(Function(r) r.Id), declined).Count = 0 Then Return result
        For Each r In attention
            result.Add(New PendingChange With {
                .Id = r.Id, .Title = r.Title, .ChangeText = r.ChangeText, .Found = r.Result.Detail, .NeedsRestart = r.NeedsRestart,
                .Ticked = Not declined.Contains(r.Id, StringComparer.OrdinalIgnoreCase)})
        Next
        Return result
    End Function

    ''' <summary>
    ''' Applies the ticked changes and remembers the unticked ones as refused. Returns what failed;
    ''' needsRestart tells whether an applied change takes effect only after Windows restarts.
    ''' </summary>
    Public Function ApplyChanges(changes As IEnumerable(Of PendingChange), ByRef needsRestart As Boolean) As List(Of String)
        Dim failed As New List(Of String)
        Dim declined = ReadDeclined()
        needsRestart = False
        For Each change In changes
            Dim id = change.Id
            declined.RemoveAll(Function(x) String.Equals(x, id, StringComparison.OrdinalIgnoreCase))
            If Not change.Ticked Then
                declined.Add(id)
                Continue For
            End If
            Dim r = Row(id)
            If r Is Nothing OrElse r.Fix Is Nothing Then Continue For
            Try
                r.Fix()
                If r.NeedsRestart Then needsRestart = True
            Catch ex As Exception
                failed.Add(r.Title & ": " & ex.Message)
            End Try
        Next
        Try
            WriteDeclined(declined)
            ' A computer set up this way counts as saved, with the limits now its own
            Using toolKey = Registry.LocalMachine.CreateSubKey(ToolKeyPath)
                If Convert.ToInt32(toolKey.GetValue("HostOptionsSaved", 0)) < HostRules.CurrentSavedLevel Then toolKey.SetValue("HostOptionsSaved", HostRules.CurrentSavedLevel, RegistryValueKind.DWord)
            End Using
        Catch ex As Exception
            failed.Add(ex.Message)
        End Try
        Return failed
    End Function

#End Region

    Private Function Row(id As String) As HealthRow
        Return HealthRows.Find(Function(r) r.Id = id)
    End Function

    Private Sub ShowHealth(id As String, result As HostHealth.HealthResult)
        Dim r = Row(id)
        r.Result = result
        r.Card.DescLabel.Text = result.Detail
        r.Card.Modified = (result.State = HostHealth.HealthState.Attention)
        If id = "guest" AndAlso result.State = HostHealth.HealthState.Ok Then
            ' Installed and in order: the button takes the service off again
            r.Button.Text = "Remove"
            r.Button.Enabled = True
        ElseIf id = "pin" Then
            ' Optional in both directions: the button keeps or releases the version
            r.Button.Text = If(PinAction = 2, "Release", If(PinAction = 1, "Keep version", "-"))
            r.Button.Enabled = PinAction <> 0
        ElseIf result.State = HostHealth.HealthState.Attention AndAlso r.Fix IsNot Nothing Then
            r.Button.Text = "Fix"
            r.Button.Enabled = True
        Else
            r.Button.Text = If(result.State = HostHealth.HealthState.Ok, "OK", "-")
            r.Button.Enabled = False
        End If
        r.Card.PerformLayout()
    End Sub

    Private Shared Function ReadDword(root As RegistryKey, path As String, name As String, missing As Integer) As Integer
        Try
            Using key = root.OpenSubKey(path, False)
                If key Is Nothing Then Return missing
                Dim value = key.GetValue(name, Nothing)
                If value Is Nothing Then Return missing
                Return Convert.ToInt32(value)
            End Using
        Catch
            Return missing
        End Try
    End Function

    Private Shared Function ReadText(root As RegistryKey, path As String, name As String) As String
        Try
            Using key = root.OpenSubKey(path, False)
                If key Is Nothing Then Return ""
                Return Convert.ToString(key.GetValue(name, ""))
            End Using
        Catch
            Return ""
        End Try
    End Function

    Private Shared Function TermsrvVersion() As String
        Try
            Dim termsrv = IO.Path.Combine(Environment.SystemDirectory, "termsrv.dll")
            If Not IO.File.Exists(termsrv) Then Return ""
            Dim info = FileVersionInfo.GetVersionInfo(termsrv)
            Return info.FileMajorPart & "." & info.FileMinorPart & "." & info.FileBuildPart & "." & info.FilePrivatePart
        Catch
            Return ""
        End Try
    End Function

    ''' <summary>
    ''' Reads the state of this computer (not of the switches in the window) and shows it.
    ''' The two rows that need PowerShell are filled in a moment later, from another thread.
    ''' </summary>
    Private Sub RefreshHealth()
        Dim lm = Registry.LocalMachine
        Dim applications = AllowListKey & "\Applications\"
        ShowHealth("rdp", HostHealth.RemoteDesktop(ReadDword(lm, TerminalServerKey, "fDenyTSConnections", -1)))
        ShowHealth("entries", HostHealth.TrayEntries(
                   ReadDword(lm, AllowListKey, "fDisabledAllowList", 0) = 1,
                   ReadText(lm, applications & ExplorerAppName, "Path") <> "",
                   ReadText(lm, applications & LogoffAppName, "Path") <> ""))
        Dim guest = HostSystem.ReadGuestService(GuestExePath())
        ShowHealth("guest", HostHealth.GuestService(guest.SourceVersion, guest.Installed, guest.ImagePath, HostSystem.GuestImagePath(),
                                                    guest.InstalledVersion, guest.Running, guest.FirewallOpen, guest.Port))
        ShowHealth("uac", HostHealth.AdminPrompts(ReadDword(lm, UacKey, "PromptOnSecureDesktop", 1)))
        ShowHealth("langbar", HostHealth.LanguageBar(ReadDword(Registry.CurrentUser, LangBarKey, "ShowStatus", 4)))
        ShowHealth("wrapper", HostHealth.Wrapper(WrapperDll IsNot Nothing, WrapperWasOn, TermsrvVersion()))
        ShowHealth("session", HostHealth.OneSession(WrapperWasOn, ReadDword(lm, TerminalServerKey, "fSingleSessionPerUser", 1) = 1))
        ShowHealth("limits", HostHealth.SessionLimits(ReadDword(lm, PolicyKeyPath, "MaxDisconnectionTime", -1), ReadDword(lm, PolicyKeyPath, "RemoteAppLogoffTimeLimit", -1)))
        ShowHealth("graphics", HostHealth.Graphics(ReadDword(lm, PolicyKeyPath, "bEnumerateHWBeforeSW", 0)))
        ShowHealth("recovery", HostHealth.ServiceRecovery(HostSystem.ReadFailureActions()))
        Dim standby, hibernate As Integer
        HostSystem.ReadSleep(standby, hibernate)
        ShowHealth("sleep", HostHealth.Sleep(standby, hibernate))
        Dim version = HostSystem.ReadWindowsVersion()
        PinAction = If(version.IsServer OrElse version.DisplayVersion = "", 0, If(version.TargetEnabled, 2, 1))
        ShowHealth("pin", HostHealth.VersionPin(version.TargetEnabled, version.TargetVersion, version.DisplayVersion, version.IsServer))

        For Each id In New String() {"nic", "defender"}
            Dim r = Row(id)
            r.Result = Nothing
            r.Card.DescLabel.Text = "Checking..."
            r.Card.Modified = False
            r.Button.Text = "..."
            r.Button.Enabled = False
        Next
        SlowHealth = Nothing
        SlowHealthWaiting = Nothing
        SlowHealthRun += 1
        If SkipSlowHealth Then Return
        Dim run = SlowHealthRun
        Threading.ThreadPool.QueueUserWorkItem(Sub(state)
                                                   Dim checks = HostSystem.ReadSlowChecks()
                                                   Try
                                                       If IsDisposed Then Return
                                                       If Not IsHandleCreated Then
                                                           ' Read before the window was shown: OnShown picks it up
                                                           If run = SlowHealthRun Then SlowHealthWaiting = checks
                                                           Return
                                                       End If
                                                       BeginInvoke(New Action(Sub()
                                                                                  ' A newer refresh has started meanwhile: its result is the one to show
                                                                                  If run = SlowHealthRun Then ShowSlowHealth(checks)
                                                                              End Sub))
                                                   Catch
                                                       ' The window was closed meanwhile
                                                   End Try
                                               End Sub)
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        Dim waiting = SlowHealthWaiting
        If waiting IsNot Nothing AndAlso SlowHealth Is Nothing Then ShowSlowHealth(waiting)
    End Sub

    Private Sub ShowSlowHealth(checks As HostSystem.SlowChecks)
        SlowHealth = checks
        SlowHealthWaiting = Nothing
        ShowHealth("nic", HostHealth.NetworkPowerSaving(checks.PowerSavingAdapters))
        ShowHealth("defender", HostHealth.DefenderExclusion(If(WrapperDll Is Nothing, "", IO.Path.GetDirectoryName(WrapperDll)), checks.DefenderExclusions))
    End Sub

    Private Sub ReloadAll()
        SetValues()
        ResizeCards()
    End Sub

    Private Sub RunFix(r As HealthRow)
        If r.Fix Is Nothing Then Return
        Dim removeGuest = (r.Id = "guest" AndAlso r.Result IsNot Nothing AndAlso r.Result.State = HostHealth.HealthState.Ok)
        If removeGuest AndAlso MessageBox.Show("Remove the RemoteApp Guest service from this computer?" & vbCrLf & vbCrLf & "RemoteApp Tray will no longer be able to read the programs and the state of this computer. Apps already added keep working.",
                                               "Host Options", MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) <> DialogResult.OK Then Return
        Cursor = Cursors.WaitCursor
        Try
            If removeGuest Then
                HostSystem.RemoveGuestService()
                ' Taken off on purpose: not offered again when RemoteApp Tool starts
                SetDeclined("guest", True)
            Else
                r.Fix()
                SetDeclined(r.Id, False)
            End If
        Catch ex As Exception
            MessageBox.Show(r.Card.TitleLabel.Text & " could not be changed:" & vbCrLf & vbCrLf & ex.Message, "Host Options", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            Cursor = Cursors.Default
        End Try
        ReloadAll()
        If r.NeedsRestart AndAlso Not removeGuest Then AskRestart(Me)
    End Sub

    ''' <summary>Asks whether to restart Windows now, after a change that needs it.</summary>
    Public Shared Sub AskRestart(owner As IWin32Window)
        If MessageBox.Show(owner, "A change takes effect only after Windows is restarted." & vbCrLf & vbCrLf & "Restart Windows now? Save your work first; remote apps on this computer are closed.",
                           "RemoteApp Tool", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
        Try
            HostSystem.RestartWindows()
        Catch ex As Exception
            MessageBox.Show(owner, "Windows could not be restarted from here: " & ex.Message & vbCrLf & vbCrLf & "Restart it from the Start menu.", "RemoteApp Tool", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End Try
    End Sub

    ''' <summary>
    ''' The recommended switches of this window, saved, and every row fixed that takes part.
    ''' The RDP wrapper stays as it is: switching it restarts the Remote Desktop service.
    ''' </summary>
    Private Sub ApplyAllRecommended()
        Dim wrapperNow = WrapperWasOn
        ApplyRecommended()
        Loading = True
        Try
            WrapperToggle.Checked = wrapperNow
            SingleSessionToggle.Checked = HostRules.OneSessionRecommended(wrapperNow)
        Finally
            Loading = False
        End Try
        If Not SaveValues() Then
            ReloadAll()
            Return
        End If

        Cursor = Cursors.WaitCursor
        Dim failed As New List(Of String)
        Try
            ' The two slow rows may not have been read yet
            Dim slow = If(SlowHealth, HostSystem.ReadSlowChecks())
            ShowSlowHealth(slow)
            For Each r In HealthRows
                If Not r.InApplyAll OrElse r.Fix Is Nothing OrElse r.Result Is Nothing Then Continue For
                If r.Result.State <> HostHealth.HealthState.Attention Then Continue For
                Try
                    r.Fix()
                Catch ex As Exception
                    failed.Add(r.Card.TitleLabel.Text & ": " & ex.Message)
                End Try
            Next
        Finally
            Cursor = Cursors.Default
        End Try
        ReloadAll()
        If failed.Count > 0 Then
            MessageBox.Show("Not everything could be applied:" & vbCrLf & vbCrLf & String.Join(vbCrLf, failed.ToArray()), "Host Options", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End If
    End Sub

#End Region

    Private Const ToolKeyPath As String = "SOFTWARE\RemoteApp Tool"

    ''' <summary>
    ''' Recommended host settings for a VM used with RemoteApp Tray. Only the switches
    ''' change; nothing is written until Save.
    ''' </summary>
    Private Sub ApplyRecommended()
        DisableAllowListToggle.Checked = True
        AllowUnlistedToggle.Checked = False
        SetTimeout(RemoteAppLogoffCombo, HostRules.RecommendedRemoteAppLogoffMs)
        SetTimeout(DisconnectedCombo, HostRules.RecommendedDisconnectedMs)
        SetTimeout(IdleCombo, 0)
        LogoffToggle.Checked = False
        LogoffFromTrayToggle.Checked = True
        If WrapperToggle.Enabled Then WrapperToggle.Checked = True
        SingleSessionToggle.Checked = HostRules.OneSessionRecommended(WrapperToggle.Checked)
        UacToggle.Checked = True
        HideLangBarToggle.Checked = True
        HardwareGraphicsToggle.Checked = True
    End Sub

    ''' <summary>True once Host Options has been saved on this computer.</summary>
    Public Function SavedLevel() As Integer
        Using key = Registry.LocalMachine.OpenSubKey(ToolKeyPath, False)
            If key Is Nothing Then Return 0
            Return Convert.ToInt32(key.GetValue("HostOptionsSaved", 0))
        End Using
    End Function

    Private Sub SaveLogoffEntry(enabled As Boolean)
        ' Entry of earlier versions, no longer used by RemoteApp Tray
        SaveHiddenEntry(DisconnectAppName, "", "", "", False)
        ' "Close session" in RemoteApp Tray: logoff.exe without arguments logs off the session it runs in
        SaveHiddenEntry(LogoffAppName, "Close session (RemoteApp Tray)", IO.Path.Combine(Environment.SystemDirectory, "logoff.exe"), "", enabled)
        ' Explorer always opens a window on This PC, so it does not try to start as the shell of the session
        SaveHiddenEntry(ExplorerAppName, "File Explorer (RemoteApp Tray)", IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", enabled)
        ' Entry of 6.7.0.0, when RemoteApp Guest was started as a RemoteApp; it is a service now
        SaveHiddenEntry(GuestData.GuestAppName, "", "", "", False)
    End Sub

    ''' <summary>RemoteApp Guest is delivered in the folder of RemoteApp Tool.</summary>
    Private Shared Function GuestExePath() As String
        Return IO.Path.Combine(Application.StartupPath, GuestData.GuestExeName)
    End Function

    Private Sub SaveHiddenEntry(appName As String, fullName As String, exe As String, commandLine As String, enabled As Boolean, Optional clientArguments As Boolean = False)
        Dim path = AllowListKey & "\Applications\" & appName
        If enabled Then
            Using appKey = Registry.LocalMachine.CreateSubKey(path)
                appKey.SetValue("Name", fullName, RegistryValueKind.String)
                appKey.SetValue("Path", exe, RegistryValueKind.String)
                appKey.SetValue("VPath", exe, RegistryValueKind.String)
                ' CommandLineSetting: 0 = no arguments, 1 = arguments given by the client, 2 = always RequiredCommandLine
                appKey.SetValue("RequiredCommandLine", commandLine, RegistryValueKind.String)
                appKey.SetValue("CommandLineSetting", If(clientArguments, 1, If(commandLine = "", 0, 2)), RegistryValueKind.DWord)
                appKey.SetValue("IconPath", exe, RegistryValueKind.String)
                appKey.SetValue("IconIndex", 0, RegistryValueKind.DWord)
                appKey.SetValue("ShowInTSWA", 0, RegistryValueKind.DWord)
            End Using
        Else
            Registry.LocalMachine.DeleteSubKeyTree(path, False)
        End If
    End Sub

    ''' <summary>Finds an installed wrapper DLL and whether TermService uses it.</summary>
    Private Sub LoadWrapperState()
        Dim current = ""
        Using p = Registry.LocalMachine.OpenSubKey(TermServiceParametersKey, False)
            If p IsNot Nothing Then current = Convert.ToString(p.GetValue("ServiceDll", "", RegistryValueOptions.DoNotExpandEnvironmentNames))
        End Using

        Dim folder = IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "RDP Wrapper")
        WrapperDll = Nothing
        For Each dllName In {"termwrap.dll", "rdpwrap.dll"}
            If IO.File.Exists(IO.Path.Combine(folder, dllName)) Then
                WrapperDll = IO.Path.Combine(folder, dllName)
                Exit For
            End If
        Next

        Dim usingWrapper = HostRules.IsWrapperDll(current)
        PreviousServiceDll = If(current = "", DefaultServiceDll, current)
        WrapperWasOn = usingWrapper
        WrapperToggle.Checked = usingWrapper
        WrapperToggle.Enabled = usingWrapper OrElse WrapperDll IsNot Nothing

        If usingWrapper Then
            WrapperStatusLabel.Text = "Active: the Remote Desktop service runs through " & current & "."
        ElseIf WrapperDll IsNot Nothing Then
            WrapperStatusLabel.Text = "Installed but not active: " & WrapperDll & ". One active session on this computer."
        Else
            WrapperStatusLabel.Text = "Not installed. One active session on this computer: signing in at the console disconnects the remote apps, and the other way round."
        End If

        ' The wrapper works only with the termsrv.dll versions it knows; "Active" above is read from the registry only
        Try
            Dim termsrv = IO.Path.Combine(Environment.SystemDirectory, "termsrv.dll")
            If IO.File.Exists(termsrv) Then
                Dim info = FileVersionInfo.GetVersionInfo(termsrv)
                WrapperStatusLabel.Text &= " termsrv.dll " & info.FileMajorPart & "." & info.FileMinorPart & "." & info.FileBuildPart & "." & info.FilePrivatePart & "."
                If usingWrapper Then WrapperStatusLabel.Text &= " If multiple sessions stop working after a Windows update, check it with offset-finder.exe of rdprrap (see the guide)."
            End If
        Catch
        End Try

        Try
            Using state = Registry.LocalMachine.OpenSubKey(RdprrapStateKey, False)
                If state IsNot Nothing AndAlso WrapperDll IsNot Nothing AndAlso
                   HostRules.OriginalDllIsWrapper(Convert.ToString(state.GetValue("OriginalServiceDll", "")), IO.Path.GetDirectoryName(WrapperDll)) Then
                    WrapperStatusLabel.Text &= " Warning: the rdprrap installer has the wrapper itself saved as the original DLL; do not run its uninstall, switch the wrapper off here instead."
                End If
            End Using
        Catch
        End Try
    End Sub

    ''' <summary>
    ''' After a wrapper switch that did not happen: shows the real wrapper state and puts
    ''' 'One session per user', already saved for the other state, back in line with it.
    ''' </summary>
    Private Sub KeepSingleSessionWithWrapper()
        ReloadWrapperState()
        Try
            SingleSessionToggle.Checked = HostRules.OneSessionRecommended(WrapperWasOn)
            Using terminalServer = Registry.LocalMachine.CreateSubKey(TerminalServerKey)
                terminalServer.SetValue("fSingleSessionPerUser", If(SingleSessionToggle.Checked, 1, 0), RegistryValueKind.DWord)
            End Using
        Catch
        End Try
    End Sub

    Private Sub ReloadWrapperState()
        Loading = True
        Try
            LoadWrapperState()
        Finally
            Loading = False
        End Try
    End Sub

    ''' <summary>The Windows services and the service DLL value, for HostRules.SwitchServiceDll.</summary>
    Private Class WindowsServiceControl
        Implements HostRules.IServiceControl

        Private Shared ReadOnly Timeout As TimeSpan = TimeSpan.FromSeconds(30)

        Public Function IsRunning(serviceName As String) As Boolean Implements HostRules.IServiceControl.IsRunning
            Using service As New ServiceProcess.ServiceController(serviceName)
                Return service.Status <> ServiceProcess.ServiceControllerStatus.Stopped
            End Using
        End Function

        Public Sub StopService(serviceName As String) Implements HostRules.IServiceControl.StopService
            Using service As New ServiceProcess.ServiceController(serviceName)
                If service.Status = ServiceProcess.ServiceControllerStatus.Stopped Then Return
                If service.Status <> ServiceProcess.ServiceControllerStatus.StopPending Then service.Stop() ' also stops the dependent services
                service.WaitForStatus(ServiceProcess.ServiceControllerStatus.Stopped, Timeout)
            End Using
        End Sub

        Public Sub StartService(serviceName As String) Implements HostRules.IServiceControl.StartService
            Using service As New ServiceProcess.ServiceController(serviceName)
                If service.Status = ServiceProcess.ServiceControllerStatus.Running Then Return
                If service.Status <> ServiceProcess.ServiceControllerStatus.StartPending Then service.Start()
                service.WaitForStatus(ServiceProcess.ServiceControllerStatus.Running, Timeout)
            End Using
        End Sub

        Public Sub SetServiceDll(path As String) Implements HostRules.IServiceControl.SetServiceDll
            Using p = Registry.LocalMachine.CreateSubKey(TermServiceParametersKey)
                p.SetValue("ServiceDll", path, RegistryValueKind.ExpandString)
            End Using
        End Sub
    End Class

    ''' <summary>
    ''' Switches TermService between the wrapper and termsrv.dll and restarts it.
    ''' Returns False when the service was left on, or put back to, the previous DLL.
    ''' </summary>
    Private Function SaveWrapper(enabled As Boolean) As Boolean
        If enabled AndAlso WrapperDll Is Nothing Then Return True
        Dim answer = MessageBox.Show("The Remote Desktop service will restart now. All remote sessions and apps on this computer are disconnected." & vbCrLf & vbCrLf & "Continue?",
                                     "Host Options", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning)
        If answer <> DialogResult.OK Then Return False

        Dim result = HostRules.SwitchServiceDll(New WindowsServiceControl(), If(enabled, WrapperDll, DefaultServiceDll), PreviousServiceDll)
        If result.Outcome = HostRules.SwitchOutcome.Switched Then Return True
        MessageBox.Show(result.Message, "Host Options", MessageBoxButtons.OK, If(result.Outcome = HostRules.SwitchOutcome.RolledBack, MessageBoxIcon.Warning, MessageBoxIcon.Error))
        Return False
    End Function

End Class
