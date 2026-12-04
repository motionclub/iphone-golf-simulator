// 12-02 memory plan, phase 1: what iOS counts against the app (the process footprint, the number its per-process limit is
// checked against) and how much is left before that limit (os_proc_available_memory). Read by GolfArcade.Game.PhoneMemory for
// perf_probe.txt. Cheap: two kernel calls.
#import <Foundation/Foundation.h>
#include <mach/mach.h>
#include <os/proc.h>

extern "C" long long GolfMemory_Footprint(void)
{
    task_vm_info_data_t info; mach_msg_type_number_t count = TASK_VM_INFO_COUNT;
    if (task_info(mach_task_self(), TASK_VM_INFO, (task_info_t)&info, &count) != KERN_SUCCESS) return -1;
    return (long long)info.phys_footprint;
}

extern "C" long long GolfMemory_Available(void)
{
    if (@available(iOS 13.0, *)) return (long long)os_proc_available_memory();
    return -1;
}
