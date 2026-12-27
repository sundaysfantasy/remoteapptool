''' <summary>
''' Rules of Host Options that need no window: recommended values and the switch
''' of the Remote Desktop service between termsrv.dll and the RDP wrapper.
''' </summary>
Public Module HostRules

    ''' <summary>
    ''' Policy RemoteAppLogoffTimeLimit: not configured (-1). Tested on Windows 11 26200: with 30 seconds,
    ''' sessions cut off with TIA Portal or cmd open were logged off after 30 seconds as well.
    ''' </summary>
    Public Const RecommendedRemoteAppLogoffMs As Integer = -1
    ''' <summary>Written as HostOptionsSaved on Save; lower values were saved with other recommended limits.</summary>
    Public Const CurrentSavedLevel As Integer = 2
    ''' <summary>Time limit for any disconnected session, such as one cut off with programs open (policy MaxDisconnectionTime).</summary>
    Public Const RecommendedDisconnectedMs As Integer = 7200000
    ''' <summary>DWMFRAMEINTERVAL value for a maximum of 60 frames per second.</summary>
    Public Const FrameInterval60Fps As Integer = 15

    ''' <summary>With the wrapper every connection has its own session; without it the user has one.</summary>
    Public Function OneSessionRecommended(wrapperOn As Boolean) As Boolean
        Return Not wrapperOn
    End Function

    ''' <summary>
    ''' The limits recommended by earlier versions, both of which end a session cut off with
    ''' programs open after 30 seconds: up to 6.5.4.0 (30 s for every disconnected session) and
    ''' 6.6.0.0 (30 s RemoteApp limit with 2 hours). Values in milliseconds, -1 = not configured.
    ''' </summary>
    Public Function IsOldRecommendedLimits(disconnectedMs As Integer, remoteAppLogoffMs As Integer) As Boolean
        Return (disconnectedMs = 30000 AndAlso remoteAppLogoffMs < 0) OrElse
               (disconnectedMs = RecommendedDisconnectedMs AndAlso remoteAppLogoffMs = 30000)
    End Function

    ''' <summary>
    ''' True when Host Options replaces the limits in the window: they are an old recommendation and
    ''' were saved by a version that recommended them. Limits saved by this version are the user's choice.
    ''' </summary>
    Public Function LimitsNeedReplacing(savedLevel As Integer, disconnectedMs As Integer, remoteAppLogoffMs As Integer) As Boolean
        Return savedLevel >= 1 AndAlso savedLevel < CurrentSavedLevel AndAlso IsOldRecommendedLimits(disconnectedMs, remoteAppLogoffMs)
    End Function

    ''' <summary>
    ''' True when the DLL the rdprrap installer saved as the original one is the wrapper itself
    ''' (after install --force with the wrapper active). Its uninstall would then leave the
    ''' service pointing to a deleted file.
    ''' </summary>
    Public Function OriginalDllIsWrapper(originalDll As String, wrapperFolder As String) As Boolean
        If String.IsNullOrEmpty(originalDll) OrElse String.IsNullOrEmpty(wrapperFolder) Then Return False
        Dim folder = wrapperFolder.TrimEnd("\"c) & "\"
        Return Environment.ExpandEnvironmentVariables(originalDll).StartsWith(folder, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>True when the service DLL is not termsrv.dll of Windows.</summary>
    Public Function IsWrapperDll(serviceDll As String) As Boolean
        If String.IsNullOrEmpty(serviceDll) Then Return False
        Return Not serviceDll.Trim().ToLowerInvariant().EndsWith("\termsrv.dll")
    End Function

    Public Const TermService As String = "TermService"

    ''' <summary>Services stopped before and started after the Remote Desktop service, as the rdprrap installer does.</summary>
    Public ReadOnly SiblingServices As String() = {"UmRdpService", "SessionEnv"}

    ''' <summary>What the switch needs from Windows; replaced by a double in the tests.</summary>
    Public Interface IServiceControl
        Function IsRunning(serviceName As String) As Boolean
        Sub StopService(serviceName As String)
        Sub StartService(serviceName As String)
        Sub SetServiceDll(path As String)
    End Interface

    Public Enum SwitchOutcome
        Switched
        RolledBack
        Failed
    End Enum

    Public Class SwitchResult
        Public Outcome As SwitchOutcome
        Public Message As String = ""
    End Class

    ''' <summary>
    ''' Sets the DLL of the Remote Desktop service and restarts it. If the service does not
    ''' start with the new DLL, the previous DLL is put back and the service started again.
    ''' The sibling services that were running are started again in every case.
    ''' </summary>
    Public Function SwitchServiceDll(control As IServiceControl, newDll As String, previousDll As String) As SwitchResult
        Dim result As New SwitchResult
        Dim wereRunning As New List(Of String)
        For Each name In SiblingServices
            Try
                If control.IsRunning(name) Then
                    wereRunning.Add(name)
                    control.StopService(name)
                End If
            Catch
                ' A sibling that does not stop does not prevent the switch
            End Try
        Next

        Try
            Try
                control.StopService(TermService)
            Catch ex As Exception
                result.Outcome = SwitchOutcome.Failed
                result.Message = "The Remote Desktop service did not stop, nothing was changed: " & ex.Message
                Return result
            End Try

            control.SetServiceDll(newDll)
            Try
                control.StartService(TermService)
                result.Outcome = SwitchOutcome.Switched
            Catch ex As Exception
                Dim firstError = ex.Message
                Try
                    control.SetServiceDll(previousDll)
                    control.StartService(TermService)
                    result.Outcome = SwitchOutcome.RolledBack
                    result.Message = "The Remote Desktop service did not start with " & newDll & " (" & firstError & "). The previous DLL was put back and the service is running again."
                Catch ex2 As Exception
                    result.Outcome = SwitchOutcome.Failed
                    result.Message = "The Remote Desktop service did not start with " & newDll & " (" & firstError & "), and not with the previous DLL either (" & ex2.Message & "). Remote Desktop is not available; use the console of the virtual machine."
                End Try
            End Try
        Finally
            For Each name In wereRunning
                Try
                    control.StartService(name)
                Catch
                End Try
            Next
        End Try
        Return result
    End Function

End Module
