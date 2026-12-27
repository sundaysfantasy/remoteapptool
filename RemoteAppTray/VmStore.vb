Imports System.Net.Sockets
Imports Microsoft.Win32

''' <summary>A VM added in RemoteApp Tray.</summary>
Public Class VmInfo
    ''' <summary>Address without port, lower case: the name the menu groups by.</summary>
    Public Host As String = ""
    Public Port As Integer = RdpBuilder.DefaultPort
    ''' <summary>Saved RDP options (text of RdpOptionsStore); empty = the recommended ones.</summary>
    Public Options As String = ""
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
                            .Options = Convert.ToString(key.GetValue("Options", ""))})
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
''' Whether the Remote Desktop port of each VM answers. Checked on other threads; the menu
''' reads the last known answer and never waits for the network.
''' </summary>
Module VmStatus

    Private ReadOnly States As New Dictionary(Of String, Boolean)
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

    ''' <summary>Starts a check of the port, unless one is already running for this VM.</summary>
    Public Sub Refresh(host As String, port As Integer)
        SyncLock Gate
            If Not Checking.Add(host) Then Return
        End SyncLock
        Threading.ThreadPool.QueueUserWorkItem(Sub(state)
                                                   Dim online = False
                                                   Try
                                                       ' Each address of the name with a socket of its own kind: a TcpClient
                                                       ' made without one tries the IPv4 addresses only
                                                       For Each address In Net.Dns.GetHostAddresses(host)
                                                           Try
                                                               Using client As New TcpClient(address.AddressFamily)
                                                                   Dim pending = client.BeginConnect(address, port, Nothing, Nothing)
                                                                   If pending.AsyncWaitHandle.WaitOne(2000) Then
                                                                       client.EndConnect(pending)
                                                                       online = client.Connected
                                                                   End If
                                                               End Using
                                                           Catch
                                                               ' Refused or unreachable on this address
                                                           End Try
                                                           If online Then Exit For
                                                       Next
                                                   Catch
                                                       online = False
                                                   End Try
                                                   SyncLock Gate
                                                       States(host) = online
                                                       Checking.Remove(host)
                                                   End SyncLock
                                               End Sub)
    End Sub

End Module
