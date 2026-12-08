(() => {
    'use strict';
    App.onReady((user) => {
        const radios = document.querySelectorAll('input[name=theme]');
        radios.forEach((r) => {
            r.checked = r.value === user.theme;
            r.addEventListener('change', async () => {
                radios.forEach((x) => (x.disabled = true));
                try {
                    await App.ui.saveTheme(r.value);
                    App.ui.toast('Tema tercihiniz kaydedildi.');
                } catch (e) {
                    App.ui.toast(e.message, 'danger');
                } finally {
                    radios.forEach((x) => (x.disabled = false));
                }
            });
        });
    });
})();