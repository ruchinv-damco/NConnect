window.nconnect = {
    async copy(value, button) {

        await navigator.clipboard.writeText(value);
        if (button?.classList.contains('copy-contact')) {
            button.classList.remove('copied'); void button.offsetWidth; button.classList.add('copied');
            setTimeout(() => button.classList.remove('copied'), 900);
        }
    },
    closeDetails(element) { element.open = false; },
    download(base64, name, type) {
        const bytes = Uint8Array.from(atob(base64), c => c.charCodeAt(0));
        const url = URL.createObjectURL(new Blob([bytes], {type}));
        const a = document.createElement('a'); a.href = url; a.download = name; a.click();
        setTimeout(() => URL.revokeObjectURL(url), 60000);
    },
    previewPhoto(input) {
        const file = input.files[0];
        if (!file) return null;
        return new Promise(resolve => { const reader = new FileReader(); reader.onload = () => resolve(reader.result); reader.readAsDataURL(file); });
    }
};
