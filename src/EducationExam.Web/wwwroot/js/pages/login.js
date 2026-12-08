(() => {
    'use strict';
    App.onReady(() => {
        const params = new URLSearchParams(location.search);
        const form = document.getElementById('loginForm');
        if (params.get('changed') === '1') App.ui.showAlert(form, 'Şifreniz değiştirildi. Yeni şifrenizle giriş yapın.', 'success');

        App.ui.bindForm(form, async (values) => {
            const user = await App.auth.login(values.userName.trim(), values.password);
            App.ui.applyTheme(user.theme);
            location.replace(user.mustChangePassword ? '/sifre-degistir' : App.auth.safeReturnUrl(params.get('r')));
        });
    });
})();