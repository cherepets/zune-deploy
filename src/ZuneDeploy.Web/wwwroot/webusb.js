export let errorMessage = '';

export async function open(vendorId, productId) {
    const device = (await navigator.usb.getDevices())
        .find(d => d.vendorId === vendorId && d.productId === productId);
    if (!device) {
        return null;
    }

    await device.open();
    try {
        if (!device.configuration) {
            await device.selectConfiguration(device.configurations[0].configurationValue);
        }
        for (const { interfaceNumber, alternate } of device.configuration.interfaces) {
            const bulk = direction => alternate.endpoints.find(e => e.type === 'bulk' && e.direction === direction);
            const input = bulk('in'), output = bulk('out');
            if (!input || !output) {
                continue;
            }
            await device.claimInterface(interfaceNumber);
            await device.clearHalt('in', input.endpointNumber).catch(console.warn);
            await device.clearHalt('out', output.endpointNumber).catch(console.warn);
            return { device, input, output, data: null };
        }
        throw new Error('Failed to open WebUSB connection');
    } catch (e) {
        await device.close();
        throw e;
    }
}

export async function write({ device, output }, data, timeoutMs) {
    await transfer(device, timeoutMs, () => device.transferOut(output.endpointNumber, data));
    if (data.length > 0 && data.length % output.packetSize === 0) {
        await transfer(device, timeoutMs, () => device.transferOut(output.endpointNumber, new Uint8Array(0))); // end bulk transfer
    }
}

export async function read(handle, length, timeoutMs) {
    const { device, input } = handle;
    const size = Math.min(length, 64 * 1024);
    const result = await transfer(device, timeoutMs,
        () => device.transferIn(input.endpointNumber, size - size % input.packetSize));
    handle.data = new Uint8Array(result.data.buffer, result.data.byteOffset, result.data.byteLength); // read by GetPropertyAsByteArray in cs
}

export function close({ device }) {
    device.close().catch(console.warn);
}

async function transfer(device, timeoutMs, start) {
    let timer;
    try {
        const timeout = new Promise((_, reject) => {
            timer = setTimeout(() => {
                reject(new Error('timed out'));
                device.close().catch(console.warn);
            }, timeoutMs);
        });
        const result = await Promise.race([start(), timeout]);
        if (result.status !== 'ok') {
            throw new Error(result.status);
        }
        return result;
    } catch (e) {
        errorMessage = `USB failed: ${e}`;
        throw new Error(errorMessage);
    } finally {
        clearTimeout(timer);
    }
}
