// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Globalization;
using Microsoft.Win32.SafeHandles;

internal static partial class Interop
{
    internal static partial class Sys
    {
        internal static class FileDescriptors
        {
            // Embedded hosts can supply dedicated pipes without redirecting the entire process.
            // The host owns these descriptors; ConsolePal duplicates them for each stream.
            internal static readonly SafeFileHandle STDIN_FILENO = GetDescriptor("DOTNET_ANDROID_STDIN_FD", 0);
            internal static readonly SafeFileHandle STDOUT_FILENO = GetDescriptor("DOTNET_ANDROID_STDOUT_FD", 1);
            internal static readonly SafeFileHandle STDERR_FILENO = GetDescriptor("DOTNET_ANDROID_STDERR_FD", 2);

            private static SafeFileHandle GetDescriptor(string name, int fallback)
            {
                string? value = Environment.GetEnvironmentVariable(name);
                int fd = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) ? parsed : fallback;
                return new SafeFileHandle(fd, ownsHandle: false);
            }
        }
    }
}
