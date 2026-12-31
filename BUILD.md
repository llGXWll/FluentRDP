# Building FluentRDP

Use Windows 11 x64 with Windows PowerShell 5.1, .NET Framework 4.8 and the Microsoft RDP ActiveX component. No SDK or third-party packages are required.

1. Unpack into a writable directory. In PowerShell run ./Build.ps1. Interop.ps1 reads the local mstscax.dll type library without registering it. Its generated managed metadata is embedded into FluentRDP.exe. The native control itself remains part of Windows.
2. Copy just FluentRDP.exe to a clean writable test folder. Run it there with --self-test. The process writes test-ok.txt or test-error.txt, WPF preview PNGs and a directory of synthetic data. This mode does not call Connect. The application is a GUI executable, so use Start-Process with -Wait to collect its exit status.
3. Optional local callback test after building from source: run ./qa/RunLoopback.ps1. It opens a temporary TCP listener on IPv6 loopback, accepts the local control connection and immediately closes it. No actual remote account or remote server is used. Run only on a machine with IPv6 loopback available.

The app does not modify file associations or request elevated privileges. The portable executable is unsigned. To regenerate metadata after updating the system control, use a clean copy of this source archive.
