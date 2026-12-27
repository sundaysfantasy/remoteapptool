Imports System.Net
Imports System.Threading

''' <summary>Small window shown while something is read from a VM; Cancel stops waiting for it.</summary>
Public Class BusyWindow
    Inherits Form

    Private ReadOnly Ticker As New Windows.Forms.Timer With {.Interval = 150}
    Private Finished As Boolean

    Private Sub New(message As String)
        Text = "RemoteApp Tray"
        Font = UiFont(9)
        BackColor = WindowBack
        StartPosition = FormStartPosition.CenterScreen
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        ShowInTaskbar = True
        ClientSize = New Size(Px(420), Px(120))
        Dim label As New Label With {.Text = message, .Location = New Point(Px(20), Px(20)), .Size = New Size(Px(380), Px(40)), .ForeColor = TextPrimary}
        Dim cancelButton = MakeButton("Cancel")
        cancelButton.Location = New Point(ClientSize.Width - cancelButton.Width - Px(20), ClientSize.Height - cancelButton.Height - Px(16))
        AddHandler cancelButton.Click, Sub(s, e) Close()
        Me.CancelButton = cancelButton
        Controls.Add(label)
        Controls.Add(cancelButton)
        AddHandler Ticker.Tick, Sub(s, e)
                                    If Finished Then
                                        Ticker.Stop()
                                        DialogResult = DialogResult.OK
                                        Close()
                                    End If
                                End Sub
        AddHandler FormClosed, Sub(s, e) Ticker.Dispose()
        Ticker.Start()
    End Sub

    ''' <summary>
    ''' Runs work on another thread while the window is shown. Returns False when the user
    ''' cancelled; the work then finishes unseen and its result is dropped.
    ''' </summary>
    Public Shared Function Run(message As String, work As Action) As Boolean
        Using window As New BusyWindow(message)
            ThreadPool.QueueUserWorkItem(Sub(state)
                                             Try
                                                 work()
                                             Finally
                                                 window.Finished = True
                                             End Try
                                         End Sub)
            Return window.ShowDialog() = DialogResult.OK
        End Using
    End Function

End Class

''' <summary>What RemoteApp Tray last learned from RemoteApp Guest on a VM.</summary>
Public Class GuestAnswer
    Public Report As GuestReport
    Public Problem As GuestProblem = GuestProblem.None
    ''' <summary>True when no user and password are saved for the VM, so nothing was asked.</summary>
    Public NoCredentials As Boolean
    Public Detail As String = ""
End Class

''' <summary>Asks RemoteApp Guest, the service in the VM, with the credentials saved for that VM.</summary>
Module GuestClient

    ''' <summary>A saved "user" or ".\user" is an account of the VM itself.</summary>
    Private Function CredentialFor(host As String) As NetworkCredential
        Dim user As String = Nothing
        Dim password As String = Nothing
        If Not CredentialStore.Read(host, user, password) OrElse String.IsNullOrEmpty(user) Then Return Nothing
        Dim domain As String = Nothing
        Dim name As String = Nothing
        GuestData.SplitAccount(user, domain, name)
        If domain = "." Then domain = ""
        Return New NetworkCredential(name, password, domain)
    End Function

    Public Function Ask(host As String, command As String, timeoutMs As Integer) As GuestAnswer
        Dim answer As New GuestAnswer
        Try
            Dim credential = CredentialFor(host)
            If credential Is Nothing Then
                answer.NoCredentials = True
                Return answer
            End If
            answer.Report = GuestData.Ask(host, VmStore.FindOrDefault(host).GuestPort, credential, command, timeoutMs)
        Catch ex As GuestException
            answer.Problem = ex.Problem
            answer.Detail = ex.Message
        Catch ex As Exception
            answer.Problem = GuestProblem.BadAnswer
            answer.Detail = ex.Message
        End Try
        Return answer
    End Function

    ''' <summary>What to tell the user when there is no report, with what to do about it; empty when there is one.</summary>
    Public Function Explain(host As String, answer As GuestAnswer) As String
        If answer Is Nothing OrElse answer.Report IsNot Nothing Then Return ""
        If answer.NoCredentials Then Return "No user and password are saved for " & host & ". Save them in VM settings > Save credentials; RemoteApp Tray signs in to the VM with them."
        Select Case answer.Problem
            Case GuestProblem.Unreachable
                Return "The RemoteApp Guest service of " & host & " does not answer. In the VM, start RemoteApp Tool (version " & Application.ProductVersion & " or newer) and accept the changes it offers; that installs the service and opens its port."
            Case GuestProblem.Refused
                Return host & " did not accept the saved user and password. Check them in VM settings > Credentials."
            Case Else
                Return "The answer of " & host & " could not be read (" & answer.Detail & "). RemoteApp Tool in the VM may be older or newer than this RemoteApp Tray: use the same version on both."
        End Select
    End Function

    ''' <summary>The same, short enough for a line of the menu.</summary>
    Public Function ExplainShort(answer As GuestAnswer) As String
        If answer Is Nothing OrElse answer.Report IsNot Nothing Then Return ""
        If answer.NoCredentials Then Return "Save credentials to read its apps and state"
        Select Case answer.Problem
            Case GuestProblem.Unreachable
                Return "RemoteApp Guest does not answer: start RemoteApp Tool in the VM"
            Case GuestProblem.Refused
                Return "The saved user or password is not accepted"
            Case Else
                Return "The answer of the VM could not be read: use the same version in the VM"
        End Select
    End Function

End Module
