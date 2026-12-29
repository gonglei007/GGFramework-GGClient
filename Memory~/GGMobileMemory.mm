#import <Metal/Metal.h>
#import <mach/mach.h>
#import <os/proc.h>
#include <stdint.h>

extern "C" void GGReadMobileMemory(int64_t *footprint, int64_t *graphics, int64_t *available)
{
    *footprint = *graphics = *available = -1;
    task_vm_info_data_t vm = {};
    mach_msg_type_number_t count = TASK_VM_INFO_COUNT;
    if (task_info(mach_task_self(), TASK_VM_INFO, reinterpret_cast<task_info_t>(&vm), &count)
            == KERN_SUCCESS && count >= TASK_VM_INFO_REV1_COUNT)
        *footprint = vm.phys_footprint;
    if (@available(iOS 13.0, *))
        *available = os_proc_available_memory();
    if (@available(iOS 11.0, *)) {
        static id<MTLDevice> device = MTLCreateSystemDefaultDevice();
        if (device) *graphics = device.currentAllocatedSize;
    }
}
