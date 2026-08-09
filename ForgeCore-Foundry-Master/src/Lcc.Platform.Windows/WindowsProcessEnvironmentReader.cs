using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Lcc.Contracts;

namespace Lcc.Platform.Windows;

/// <summary>
/// Reads a process's environment block by walking the PEB. This is the only
/// reliable Windows way to inspect another process's environment (the value a
/// service like Ollama actually started with).
/// </summary>
public class WindowsProcessEnvironmentReader : IProcessEnvironmentReader
{
    private readonly ILogger<WindowsProcessEnvironmentReader> _logger;

    public WindowsProcessEnvironmentReader(ILogger<WindowsProcessEnvironmentReader>? logger = null)
    {
        _logger = logger ?? NullLogger<WindowsProcessEnvironmentReader>.Instance;
    }

    public bool IsSupported => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && IntPtr.Size == 8;

    public IReadOnlyDictionary<string, string> ReadEnvironment(int processId)
    {
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!IsSupported) return env;

        var hProcess = OpenProcess(ProcessAccessFlags.QueryInformation | ProcessAccessFlags.VMRead, false, processId);
        if (hProcess == IntPtr.Zero) return env;

        try
        {
            if (NtQueryInformationProcess(hProcess, 0, out var pbi, (uint)Marshal.SizeOf<ProcessBasicInformation>(), out _) != 0)
            {
                return env;
            }

            // Walk: PEB -> ProcessParameters -> Environment
            if (pbi.PebBaseAddress == IntPtr.Zero) return env;

            // x64 RTL_USER_PROCESS_PARAMETERS: Environment pointer at 0x80, EnvironmentSize at 0x88
            byte[] header = ReadBytes(hProcess, pbi.PebBaseAddress, 0x90);
            if (header.Length < 0x90) return env;

            // PEB layout: ProcessParameters at 0x20 (x64)
            byte[] peb = ReadBytes(hProcess, pbi.PebBaseAddress, 0x28);
            if (peb.Length < 0x28) return env;
            long processParamsAddr = BitConverter.ToInt64(peb, 0x20);
            if (processParamsAddr == 0) return env;

            byte[] paramsBlock = ReadBytes(hProcess, new IntPtr(processParamsAddr), 0x90);
            if (paramsBlock.Length < 0x90) return env;

            long envAddr = BitConverter.ToInt64(paramsBlock, 0x80);
            int envSize = BitConverter.ToInt32(paramsBlock, 0x88);
            if (envAddr == 0 || envSize <= 0) return env;

            byte[] raw = ReadBytes(hProcess, new IntPtr(envAddr), envSize);
            return ParseEnvironmentBlock(raw, env);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Could not read the environment block of process {ProcessId}; falling back to persisted values.",
                processId);
            return env;
        }
        finally
        {
            CloseHandle(hProcess);
        }
    }

    private static byte[] ReadBytes(IntPtr hProcess, IntPtr address, int size)
    {
        var buffer = new byte[size];
        if (!ReadProcessMemory(hProcess, address, buffer, (uint)size, out _))
        {
            return Array.Empty<byte>();
        }
        return buffer;
    }

    private static IReadOnlyDictionary<string, string> ParseEnvironmentBlock(byte[] raw, Dictionary<string, string> env)
    {
        int i = 0;
        while (i + 1 < raw.Length)
        {
            int end = i;
            while (end + 1 < raw.Length && !(raw[end] == 0 && raw[end + 1] == 0))
            {
                end += 2;
            }

            int len = end - i;
            if (len > 0)
            {
                string entry = System.Text.Encoding.Unicode.GetString(raw, i, len);
                int eq = entry.IndexOf('=');
                if (eq > 0 && !entry.StartsWith("=", StringComparison.Ordinal))
                {
                    string key = entry.Substring(0, eq);
                    string value = entry.Substring(eq + 1);
                    if (!string.IsNullOrEmpty(key))
                    {
                        env[key] = value;
                    }
                }
            }

            if (end + 1 >= raw.Length) break;
            i = end + 2;
        }

        return env;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessBasicInformation
    {
        public IntPtr Reserved1;
        public IntPtr PebBaseAddress;
        public IntPtr Reserved2_0;
        public IntPtr Reserved2_1;
        public IntPtr UniqueProcessId;
        public IntPtr Reserved3;
    }

    [Flags]
    private enum ProcessAccessFlags : uint
    {
        QueryInformation = 0x00000400,
        VMRead = 0x00000010
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(ProcessAccessFlags dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr hProcess, int processInformationClass, out ProcessBasicInformation processInformation, uint processInformationLength, out uint returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, uint dwSize, out UIntPtr lpNumberOfBytesRead);
}
