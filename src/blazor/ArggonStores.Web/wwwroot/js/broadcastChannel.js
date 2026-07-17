let channel = null;

export function initialize(dotNetRef) {
    channel = new BroadcastChannel('auth');
    channel.onmessage = (event) => {
        if (event.data && event.data.type) {
            dotNetRef.invokeMethodAsync('OnChannelMessage', event.data.type);
        }
    };
}

export function postMessage(type) {
    if (channel) {
        channel.postMessage({ type: type });
    }
}

export function close() {
    if (channel) {
        channel.close();
        channel = null;
    }
}
