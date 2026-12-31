import { dotnet } from './_framework/dotnet.js';
import * as webusb from './webusb.js';

const filters = [
    { vendorId: 0x045E, productId: 0x063E }, // hd
    { vendorId: 0x045E, productId: 0x0710 }, // sd
];

const element = id => document.getElementById(id);
const fileInput = element('file');
const button = element('install');
const progressBar = element('progress');

function log(message) {
    const output = element('log');
    output.textContent += message + '\n';
    output.scrollTop = output.scrollHeight;
}

let ready = false;
let installing = false;

function updateButton() {
    button.disabled = !ready || installing || !fileInput.files[0];
}

function progress(file, fraction) {
    progressBar.value = fraction;
    progressBar.title = file;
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
    fileInput.addEventListener('change', updateButton);
    ready = true;
    updateButton();
}

async function install(installApp) {
    element('log').textContent = '';
    const file = fileInput.files[0];
    installing = true;
    updateButton();
    try {
        await navigator.usb.requestDevice({ filters });
        progressBar.hidden = false;
        await installApp(file.name, new Uint8Array(await file.arrayBuffer()));
    } catch (e) {
        console.error(e);
        log(`Deploy Failed: ${e.message}`);
    } finally {
        progressBar.hidden = true;
        installing = false;
        updateButton();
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
