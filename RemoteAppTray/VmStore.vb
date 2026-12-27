Imports System.Net.Sockets
Imports Microsoft.Win32

''' <summary>A VM added in RemoteApp Tray.</summary>
Public Class VmInfo
    ''' <summary>Address without port, lower case: the name the menu groups by.</summary>
    Public Host As String = ""
    Public Port As Integer = RdpBuilder.DefaultPort
    ''' <summary>Saved RDP options (text of RdpOptionsStore); empty = the recommended ones.</summary>
    Public Options As String = ""
    ''' <summary>Port of the RemoteApp Guest service in the VM.</summary>
    Public GuestPort As Integer = GuestData.DefaultPort
End Class

''' <summary>The VMs added in RemoteApp Tray, kept in the registry of the user.</summary>
Module VmStore

    Private Const VmKeyPath As String = "Software\RemoteApp Tray\VMs"

    Public Function Known() As List(Of VmInfo)
        Dim result As New List(Of VmInfo)
        Try
            Using root = Registry.CurrentUser.OpenSubKey(VmKeyPath, False)
                If root Is Nothing Then Return result
                For Each name In root.GetSubKeyNames()
                    Using key = root.OpenSubKey(name, False)
                        If key Is Nothing Then Continue For
                        Dim host = Convert.ToString(key.GetValue("Host", "")).Trim().ToLowerInvariant()
                        If host = "" Then Continue For
                        result.Add(New VmInfo With {
                            .Host = host,
                            .Port = Convert.ToInt32(key.GetValue("Port", RdpBuilder.DefaultPort)),
                            .Options = Convert.ToString(key.GetValue("Options", "")),
                            .GuestPort = Convert.ToInt32(key.GetValue("GuestPort", GuestData.DefaultPort))})
                    End Using
                Next
            End Using
        Catch
        End Try
        Return result
    End Function

    Public Function Find(host As String) As VmInfo
        Return Known().Find(Function(v) v.Host = host)
    End Function

    ''' <summary>The stored VM, or one with the default port and the recommended options.</summary>
    Public Function FindOrDefault(host As String) As VmInfo
        Return If(Find(host), New VmInfo With {.Host = host})
    End Function

    Public Sub Save(vm As VmInfo)
        Using key = Registry.CurrentUser.CreateSubKey(VmKeyPath & "\" & GuestData.SafeFileName(vm.Host))
            key.SetValue("Host", vm.Host, RegistryValueKind.String)
            key.SetValue("Port", vm.Port, RegistryValueKind.DWord)
            key.SetValue("Options", vm.Options, RegistryValueKind.String)
            key.SetValue("GuestPort", vm.GuestPort, RegistryValueKind.DWord)
        End Using
    End Sub

    Public Sub Remove(host As String)
        Using root = Registry.CurrentUser.OpenSubKey(VmKeyPath, True)
            If root IsNot Nothing Then root.DeleteSubKeyTree(GuestData.SafeFileName(host), False)
        End Using
    End Sub

    ''' <summary>Folder of the .rdp files RemoteApp Tray writes for a VM, inside the apps folder.</summary>
    Public Function VmFolder(host As String) As String
        Return Path.Combine(AppsFolder, GuestData.SafeFileName(host))
    End Function

    ''' <summary>The last report of RemoteApp Guest for a VM, with the icons next to it.</summary>
    Public Function CacheFolder(host As String) As String
        Return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RemoteApp Tray"), Path.Combine("Cache", GuestData.SafeFileName(host)))
    End Function

    Public Function CachedReport(host As String) As GuestReport
        Try
            Dim file = Path.Combine(CacheFolder(host), GuestData.ReportFileName)
            If IO.File.Exists(file) Then Return GuestData.Load(file)
        Catch
        End Try
        Return Nothing
    End Function

End Module

''' <summary>
''' Whether the Remote Desktop port of each VM answers, and what its RemoteApp Guest service
''' reports. Checked on other threads; the menu reads the last known answer and never waits
''' for the network.
''' </summary>
Module VmStatus

    Private ReadOnly States As New Dictionary(Of String, Boolean)
    Private ReadOnly Guests As New Dictionary(Of String, GuestAnswer)
    Private ReadOnly Checking As New HashSet(Of String)
    Private ReadOnly Gate As New Object

    ''' <summary>True/False once checked; Nothing while not known.</summary>
    Public Function IsOnline(host As String) As Boolean?
        SyncLock Gate
            Dim value As Boolean
            If States.TryGetValue(host, value) Then Return value
            Return Nothing
        End SyncLock
    End Function

    ''' <summary>The last answer of RemoteApp Guest for the VM; Nothing while it was not asked or the VM is offline.</summary>
    Public Function Guest(host As String) As GuestAnswer
        SyncLock Gate
            Dim value As GuestAnswer = Nothing
            Guests.TryGetValue(host, value)
            Return value
        End SyncLock
    End Function

    ''' <summary>Drops what is known about the VM, for example after its credentials were changed.</summary>
    Public Sub Forget(host As String)
        SyncLock Gate
            Guests.Remove(host)
        End SyncLock
    End Sub

    ''' <summary>Keeps an answer obtained outside the regular check, so the menu shows it at once.</summary>
    Public Sub Remember(host As String, answer As GuestAnswer)
        SyncLock Gate
            Guests(host) = answer
        End SyncLock
    End Sub

    ''' <summary>Starts a check of the port, unless one is already running for this VM.</summary>
    Public Sub Refresh(host As String, port As Integer)
        SyncLock Gate
            If Not Checking.Add(host) Then Return
        End SyncLock
        Threading.ThreadPool.QueueUserWorkItem(Sub(state)
                                                   Dim online = False
                                                   Dim answer As GuestAnswer = Nothing
                                                   Try
                                                       Dim client = GuestData.ConnectAny(host, port, 2000)
                                                       If client IsNot Nothing Then
                                                           online = True
                                                           client.Close()
                                                       End If
                                                       ' A VM that is up is also asked for its state. Not again after it refused the
                                                       ' saved user and password: repeated failed sign-ins can lock the account in the VM
                                                       Dim last = Guest(host)
                                                       If last IsNot Nothing AndAlso last.Problem = GuestProblem.Refused Then
                                                           ' Kept also while the VM is off, so it is not tried again each time it comes back
                                                           answer = last
                                                       ElseIf online Then
                                                           answer = GuestClient.Ask(host, GuestData.CommandState, 4000)
                                                       End If
                                                   Catch
                                                   End Try
                                                   SyncLock Gate
                                                       States(host) = online
                                                       If answer Is Nothing Then Guests.Remove(host) Else Guests(host) = answer
                                                       Checking.Remove(host)
                                                   End SyncLock
                                               End Sub)
    End Sub

End Module
