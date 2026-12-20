using System;
using System.Runtime.InteropServices;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
using System.Runtime.InteropServices.WindowsRuntime;
[ComVisible(true), Guid("2FC57384-A068-44D7-A331-30982FCF7177"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IEffectInterop {
 [PreserveSig] int GetEffectId(out Guid id);
 [PreserveSig] int GetNamedPropertyMapping([MarshalAs(UnmanagedType.LPWStr)]string name,out uint index,out uint mapping);
 [PreserveSig] int GetPropertyCount(out uint count);
 [PreserveSig] int GetProperty(uint index,out IntPtr pointer);
 [PreserveSig] int GetSource(uint index,out IntPtr pointer);
 [PreserveSig] int GetSourceCount(out uint count);
}
[ComImport,Guid("629BDBC8-D932-4FF4-96B9-8D96C5C1E858"),InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
interface IBoxedValueFactory {
 void Empty();
 void UInt8();
 void Int16();
 void UInt16();
 void Int32();
 [PreserveSig] int MakeUInt32(uint val, out IntPtr boxed);
 void Int64();
 void UInt64();
 [PreserveSig] int MakeSingle(float val,out IntPtr boxed);
}
[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class SoftBackdrop : IGraphicsEffect, IGraphicsEffectSource, IEffectInterop {
 const int Invalid=unchecked((int)0x80070057);
 public string Name{get;set;}
 readonly IGraphicsEffectSource source;
 readonly IBoxedValueFactory values;
 public SoftBackdrop(){
  Name="Glass";source=new CompositionEffectSourceParameter("desktop");
  values=(IBoxedValueFactory)WindowsRuntimeMarshal.GetActivationFactory(typeof(Windows.Foundation.PropertyValue));
 }
 public int GetEffectId(out Guid id){id=new Guid("1FEB6D69-2FE6-4AC9-8C58-1D7F93E7A6A5");return 0;}
 public int GetNamedPropertyMapping(string name,out uint index,out uint mapping){index=0;mapping=1;return name=="BlurAmount"?0:Invalid;}
 public int GetPropertyCount(out uint count){count=3;return 0;}
 public int GetProperty(uint index,out IntPtr pointer){
  pointer=IntPtr.Zero;
  if(index==0)return values.MakeSingle(21f,out pointer);
  if(index==1||index==2)return values.MakeUInt32(1,out pointer);
  return Invalid;
 }
 public int GetSource(uint index,out IntPtr pointer){
  pointer=IntPtr.Zero;if(index!=0)return Invalid;
  pointer=Marshal.GetComInterfaceForObject(source,typeof(IGraphicsEffectSource));return 0;
 }
 public int GetSourceCount(out uint count){count=1;return 0;}
}
