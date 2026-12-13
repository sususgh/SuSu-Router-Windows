using System.Diagnostics;
using System.Text.Json;

namespace SuSuRouter.Desktop;

/// <summary>
/// Read-only host capability probe. It does not enable Hyper-V, install drivers,
/// create switches, or modify host routes.
/// </summary>
public static class OpenWrtHostCapabilityProbe
{
    public static async Task<object> ReadAsync(CancellationToken cancellationToken)
    {
        var os = Environment.OSVersion.Version;
        var qemuCandidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "qemu", "qemu-system-x86_64.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "QEMU", "qemu-system-x86_64.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "QEMU", "qemu-system-x86_64.exe")
        };
        var qemuPath = qemuCandidates.FirstOrDefault(File.Exists);

        var script = "$ErrorActionPreference='Stop'; " +
            "$cs=Get-CimInstance Win32_ComputerSystem; " +
            "$cpu=Get-CimInstance Win32_Processor | Select-Object -First 1; " +
            "$hv=(Get-CimInstance Win32_ComputerSystem).HypervisorPresent; " +
            "$features=@(); " +
            "if (Get-Command Get-WindowsOptionalFeature -ErrorAction SilentlyContinue) { " +
            "$features=@(Get-WindowsOptionalFeature -Online -ErrorAction SilentlyContinue | " +
            "Where-Object {$_.FeatureName -in @('Microsoft-Hyper-V-All','VirtualMachinePlatform','HypervisorPlatform')} | " +
            "Select-Object FeatureName,State) }; " +
            "[pscustomobject]@{manufacturer=$cs.Manufacturer; model=$cs.Model; " +
            "hypervisor_present=$hv; cpu_name=$cpu.Name; " +
            "virtualization_firmware_enabled=$cpu.VirtualizationFirmwareEnabled; " +
            "hyperv_features=$features} | ConvertTo-Json -Depth 4 -Compress";

        object? details = null;
        string? probeError = null;
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
                    Arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command " + Quote(script),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                }
            };
            process.Start();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            if (process.ExitCode == 0 && !string.IsNullOrWhiteSpace(stdout))
                details = JsonDocument.Parse(stdout).RootElement.Clone();
            else
                probeError = "PowerShell CIM probe failed (exit " + process.ExitCode + ").";
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            probeError = "Host capability probe timed out.";
        }
        catch (Exception ex)
        {
            probeError = "Host capability probe unavailable (" + ex.GetType().Name + ").";
        }

        return new
        {
            schema_version = 1,
            sample_time_utc = DateTimeOffset.UtcNow,
            os_version = os.ToString(),
            os_description = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            qemu_available = qemuPath is not null,
            qemu_executable = qemuPath,
            hyperv_management_module_available = File.Exists(Path.Combine(
                Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "Modules", "Hyper-V", "Hyper-V.psd1")),
            host_probe = details,
            probe_error = probeError,
            changes_made = false,
            status = "read_only_capability_detection_only"
        };
    }

    private static string Quote(string value) => "\"" + value.Replace("\"", "\\\"") + "\"";
}
