#include "CSProcessUtilities.h"

#include "CSDotnetUtilties.h"
#include "CSPathsUtilities.h"
#include "UnrealSharpUtilities.h"
#include "Logging/StructuredLog.h"
#include "Misc/ScopeExit.h"
#include "Misc/ScopeLock.h"

bool UnrealSharp::Process::InvokeCommand(const FString& ProgramPath, const FString& Arguments, int32& OutReturnCode, FString& Output, const FString* InWorkingDirectory, const FCSCommandError& OnError, bool bUATChild)
{
	const double StartTime = FPlatformTime::Seconds();
	const FString ProgramName = FPaths::GetBaseFilename(ProgramPath);
	const FString WorkingDirectory = InWorkingDirectory ? *InWorkingDirectory : FPaths::GetPath(ProgramPath);

	void* ReadPipe = nullptr;
	void* WritePipe = nullptr;
    
	if (!FPlatformProcess::CreatePipe(ReadPipe, WritePipe))
	{
		const FString FullError = FString::Printf(TEXT("%s: failed to create pipe."), *ProgramName);
		UE_LOGFMT(LogUnrealSharpUtilities, Error, "{0}", FullError);
        
		if (OnError.IsBound())
		{
			OnError.Execute(FullError);
		}
        
		return false;
	}

	FProcHandle ProcHandle;
	{
		// UnrealSharp Mobile: the parent UAT owns the startup mutex during Cook.
		// Serialize plugin launches and restore the flags before waiting or reporting errors.
		static FCriticalSection LaunchLock;
		FScopeLock Guard(&LaunchLock);
		const TCHAR* Mutex = TEXT("uebp_UATMutexNoWait");
		const TCHAR* Child = TEXT("uebp_UATChildInstance");
		FString PreviousMutex, PreviousChild;
		if (bUATChild)
		{
			PreviousMutex = FPlatformMisc::GetEnvironmentVariable(Mutex);
			PreviousChild = FPlatformMisc::GetEnvironmentVariable(Child);
			FPlatformMisc::SetEnvironmentVar(Mutex, TEXT("1"));
			FPlatformMisc::SetEnvironmentVar(Child, TEXT("1"));
		}
		ON_SCOPE_EXIT
		{
			if (bUATChild)
			{
				FPlatformMisc::SetEnvironmentVar(Mutex, *PreviousMutex);
				FPlatformMisc::SetEnvironmentVar(Child, *PreviousChild);
			}
		};
		ProcHandle = FPlatformProcess::CreateProc(*ProgramPath, *Arguments,
			false, true, true, nullptr, 0, *WorkingDirectory, WritePipe, nullptr);
	}

	if (!ProcHandle.IsValid())
	{
		FPlatformProcess::ClosePipe(ReadPipe, WritePipe);
        
		const FString FullError = FString::Printf(TEXT("%s: failed to launch process."), *ProgramName);
		UE_LOGFMT(LogUnrealSharpUtilities, Error, "{0}", FullError);
        
		if (OnError.IsBound())
		{
			OnError.Execute(FullError);
		}
        
		return false;
	}

	Output.Reset();
	while (FPlatformProcess::IsProcRunning(ProcHandle))
	{
		Output += FPlatformProcess::ReadPipe(ReadPipe);
		FPlatformProcess::Sleep(0.01f);
	}
	Output += FPlatformProcess::ReadPipe(ReadPipe);

	FPlatformProcess::GetProcReturnCode(ProcHandle, &OutReturnCode);
	FPlatformProcess::CloseProc(ProcHandle);
	FPlatformProcess::ClosePipe(ReadPipe, WritePipe);

	if (OutReturnCode != 0)
	{
		const FString FullError = FString::Printf(TEXT("%s task failed:\n%s"), *ProgramName, *Output);
		UE_LOGFMT(LogUnrealSharpUtilities, Error, "{0}", FullError);
        
		if (OnError.IsBound())
		{
			OnError.Execute(FullError);
		}
        
		return false;
	}

	const double ElapsedTime = FPlatformTime::Seconds() - StartTime;
	UE_LOGFMT(LogUnrealSharpUtilities, Display, "{0} task completed in {1} seconds.", ProgramName, ElapsedTime);
	return true;
}

bool UnrealSharp::Process::InvokeDotNet(const FString& Arguments, const FString* InWorkingDirectory, const FCSCommandError& OnError)
{
	FString Output;
	int32 OutReturnCode = 0;
	return InvokeCommand(DotNetUtilities::GetDotNetExecutablePath(), Arguments, OutReturnCode, Output, InWorkingDirectory, OnError);
}

bool UnrealSharp::Process::InvokeDotNetBuild(const FString& RootFolder, const FString& AdditionalArguments, const FCSCommandError& OnError)
{
	const FString Args = FString::Printf(TEXT("build \"%s\" %s"), *RootFolder, *AdditionalArguments);
	return InvokeDotNet(Args, nullptr, OnError);
}

bool UnrealSharp::Process::InvokeDotNetBuild(const FCSCommandError& OnError)
{
	return InvokeDotNetBuild(Paths::GetScriptFolderDirectory(), {}, OnError);
}
