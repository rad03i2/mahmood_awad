using System.Runtime.InteropServices;

namespace StoreDebt;

// Native Windows Core Audio, no external executable, keyboard emulation or
// per-launch volume forcing. Only the default rendering endpoint is affected.
public static class WindowsMasterVolume
{
    public static VolumeAttempt SetMaximum()
    {
        if(!OperatingSystem.IsWindows())return VolumeAttempt.Unavailable;
        object? enumeratorObject=null,endpointObject=null;
        IMMDevice? endpoint=null;
        bool touching=false;
        try
        {
            var type=Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
            if(type==null)return VolumeAttempt.Unavailable;
            enumeratorObject=Activator.CreateInstance(type);
            if(enumeratorObject is not IMMDeviceEnumerator enumerator)return VolumeAttempt.Unavailable;
            if(enumerator.GetDefaultAudioEndpoint(0,1,out endpoint)<0||endpoint==null)
                if(enumerator.GetDefaultAudioEndpoint(0,0,out endpoint)<0||endpoint==null)return VolumeAttempt.Unavailable;
            Guid iid=typeof(IAudioEndpointVolume).GUID;
            if(endpoint.Activate(ref iid,23,IntPtr.Zero,out endpointObject)<0||
                endpointObject is not IAudioEndpointVolume volume)return VolumeAttempt.Unavailable;
            touching=true;
            return ApplyEndpoint(
                level=>Marshal.ThrowExceptionForHR(volume.SetMasterVolumeLevelScalar(level,IntPtr.Zero)),
                mute=>Marshal.ThrowExceptionForHR(volume.SetMute(mute,IntPtr.Zero)),
                ()=>{Marshal.ThrowExceptionForHR(volume.GetMasterVolumeLevelScalar(out float level));return level;},
                ()=>{Marshal.ThrowExceptionForHR(volume.GetMute(out bool muted));return muted;});
        }
        catch{return touching?VolumeAttempt.Failed:VolumeAttempt.Unavailable;}
        finally
        {
            if(endpointObject!=null&&Marshal.IsComObject(endpointObject))Marshal.ReleaseComObject(endpointObject);
            if(endpoint!=null&&Marshal.IsComObject(endpoint))Marshal.ReleaseComObject(endpoint);
            if(enumeratorObject!=null&&Marshal.IsComObject(enumeratorObject))Marshal.ReleaseComObject(enumeratorObject);
        }
    }

    // Testable endpoint operation; a success requires verified maximum and unmuted state.
    public static VolumeAttempt ApplyEndpoint(Action<float> setLevel,Action<bool> setMute,Func<float> getLevel,Func<bool> getMute)
    {
        setLevel(1f);setMute(false);
        return getLevel()>=.999f&&!getMute()?VolumeAttempt.Applied:VolumeAttempt.Failed;
    }

    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow,uint mask,out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow,int role,out IMMDevice? device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid,uint context,IntPtr parameters,
            [MarshalAs(UnmanagedType.IUnknown)]out object? instance);
    }
    // The native vtable order through GetMute must remain identical to
    // endpointvolume.h (including the unused methods).
    [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr callback);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr callback);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float db,IntPtr context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level,IntPtr context);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel,float db,IntPtr context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel,float level,IntPtr context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel,out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel,out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)]bool mute,IntPtr context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)]out bool mute);
    }
}
