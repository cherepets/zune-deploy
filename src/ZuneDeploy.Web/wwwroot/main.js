import { dotnet } from './_framework/dotnet.js';
import * as webusb from './webusb.js';

const filters = [
    { vendorId: 0x045E, productId: 0x063E }, // hd
    { vendorId: 0x045E, productId: 0x0710 }, // sd
];

const pickerOptions = {
    types: [{ description: 'Application', accept: { 'application/octet-stream': ['.ccgame', '.zip'] } }],
    excludeAcceptAllOption: true,
};

const element = id => document.getElementById(id);
const button = element('install');
const progressBar = element('progress');
const output = element('log');

function log(message) {
    output.textContent += message + '\n';
    output.scrollTop = output.scrollHeight;
}

function progress(fraction) {
    progressBar.value = fraction;
}

async function start() {
    if (!navigator.usb) {
        element('app').hidden = true;
        element('unsupported').hidden = false;
        return;
    }

    removeTimerDelay();
    const { setModuleImports, getAssemblyExports, getConfig } = await dotnet.create();
    setModuleImports('webusb', webusb);
    setModuleImports('page', { log, progress });
    const exports = await getAssemblyExports(getConfig().mainAssemblyName);

    button.addEventListener('click', () => install(exports.ZuneDeploy.Web.Wasm.Install));
    output.addEventListener('click', () => {
        if (getSelection().isCollapsed) {
            button.click();
        }
    });
    button.disabled = false;
}

async function install(installApp) {
    button.disabled = true;
    try {
        const [handle] = await showOpenFilePicker(pickerOptions);
        const file = await handle.getFile();
        output.textContent = '';
        progressBar.value = 0;
        button.hidden = true;
        const devices = await navigator.usb.getDevices();
        if (!devices.some(d => filters.some(f => f.vendorId === d.vendorId && f.productId === d.productId))) {
            await navigator.usb.requestDevice({ filters });
        }
        await installApp(file.name, new Uint8Array(await file.arrayBuffer()));
    } catch (e) {
        if (e.name !== 'AbortError') {
            console.error(e);
            output.textContent = e.message.startsWith('USB failed') ? webusb.errorMessage : e.message;
        }
    } finally {
        button.hidden = false;
        button.disabled = false;
        output.scrollTop = output.scrollHeight;
    }
}

// https://stackoverflow.com/a/9647221/1876990
function removeTimerDelay() {
    const setTimeoutWithDelay = globalThis.setTimeout.bind(globalThis);
    const callbacks = [];
    const channel = new MessageChannel();
    channel.port1.onmessage = () => callbacks.shift()();
    globalThis.setTimeout = (callback, delay, ...args) => {
        if (delay > 0) {
            return setTimeoutWithDelay(callback, delay, ...args);
        }
        callbacks.push(() => callback(...args));
        channel.port2.postMessage(null);
    };
}

start().catch(e => {
    console.error(e);
    log(`Failed to start: ${e.message}`);
});
