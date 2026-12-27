namespace StoreDebt;

public enum VolumeAttempt { Unavailable, Applied, Failed }
public enum VolumeBoostResult { Skipped, Applied, Unavailable, Failed }

// One release only. This claim is persisted BEFORE touching the volume. A crash
// or relaunch cannot make it run again, and future releases are explicitly excluded.
public static class ReleaseVolumeBoost
{
    public const string TargetVersion="1.2.4";
    public const string MarkerName="one-time-volume-1.2.4.done";
    public static Task<VolumeBoostResult> RunOnce(string root,string version,Func<VolumeAttempt> apply,
        CancellationToken token=default,Func<CancellationToken,Task>? delay=null)
    {
        if(version!=TargetVersion||token.IsCancellationRequested)return Task.FromResult(VolumeBoostResult.Skipped);
        try
        {
            Directory.CreateDirectory(root);
            using var claim=new FileStream(Path.Combine(root,MarkerName),FileMode.CreateNew,FileAccess.Write,FileShare.Read);
            claim.WriteByte(1);claim.Flush(true);
        }
        catch(IOException){return Task.FromResult(VolumeBoostResult.Skipped); }
        catch(UnauthorizedAccessException){return Task.FromResult(VolumeBoostResult.Skipped); }

        // Claim synchronously, then perform the system operation on a worker.
        return Task.Run(Apply);
        async Task<VolumeBoostResult> Apply()
        {
        // Audio services may not yet be ready at sign-in. Retry only while no
        // endpoint was touched, only during this launch, and never after failure
        // of an actual volume-setting attempt.
        try
        {
            for(int i=0;i<12;i++)
            {
                token.ThrowIfCancellationRequested();
                var result=apply();
                if(result==VolumeAttempt.Applied)return VolumeBoostResult.Applied;
                if(result==VolumeAttempt.Failed)return VolumeBoostResult.Failed;
                if(i<11)await (delay?.Invoke(token)??Task.Delay(750,token));
            }
        }
        catch(OperationCanceledException){return VolumeBoostResult.Skipped;}
        catch{return VolumeBoostResult.Failed;}
        return VolumeBoostResult.Unavailable;
        }
    }
}
