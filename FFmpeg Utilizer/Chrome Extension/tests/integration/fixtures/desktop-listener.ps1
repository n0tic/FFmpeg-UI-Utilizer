param([Parameter(Mandatory = $true)][string]$DesktopExe)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$assembly = [Reflection.Assembly]::LoadFrom($DesktopExe)
$mainType = $assembly.GetType('FFmpeg_Utilizer.Main', $true)
$flags = [Reflection.BindingFlags]'Instance, Public, NonPublic'
$main = [Activator]::CreateInstance($mainType)
$listener = $null
try {
    # Create a UI handle for BeginInvoke without running the regular startup handlers.
    $null = $main.Handle
    $listenerType = $assembly.GetType('FFmpeg_Utilizer.Modules.UriRequestsHandler', $true)
    $listener = [Activator]::CreateInstance($listenerType, @($main, 0))
    if (!$listener.StartServer()) { throw 'Could not start the desktop listener.' }
    $socket = $listenerType.GetField('tcpListener', $flags).GetValue($listener)
    [Console]::WriteLine("TEST_PORT $($socket.LocalEndpoint.Port)")

    $list = $mainType.GetField('M3U8_listView', $flags).GetValue($main)
    $count = $list.Items.Count
    [Console]::WriteLine("TEST_QUEUE $count")
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 60 -and !$main.IsDisposed) {
        [Windows.Forms.Application]::DoEvents()
        if ($count -ne $list.Items.Count) {
            $count = $list.Items.Count
            [Console]::WriteLine("TEST_QUEUE $count")
        }
        Start-Sleep -Milliseconds 20
    }
} finally {
    if ($null -ne $listener) { $listener.StopServer() }
    $main.Dispose()
}
