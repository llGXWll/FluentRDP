$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
using System.Reflection;
public class RdpTypeLib: ITypeLibImporterNotifySink {
[DllImport("oleaut32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]
static extern void LoadTypeLibEx(string file,int kind,[MarshalAs(UnmanagedType.Interface)] out object lib);
public static void Make(string name){
 object lib; LoadTypeLibEx(Environment.SystemDirectory+@"\mstscax.dll",2,out lib);
 var ab = new TypeLibConverter().ConvertTypeLibToAssembly(lib,name,TypeLibImporterFlags.ImportAsX64,new RdpTypeLib(),null,null,"RdpInterop",null);
 ab.Save(System.IO.Path.GetFileName(name));
}
public void ReportEvent(ImporterEventKind k,int c,string m){}
public Assembly ResolveRef(object t){return null;}
}
"@
[RdpTypeLib]::Make((Join-Path $PSScriptRoot 'RdpInterop.dll'))
