(() => {
    'use strict';
    App.onReady((user) => {
        if (user.mustChangePassword) document.getElementById('mustChangeInfo').classList.remove('d-none');
        const form = document.getElementById('changePasswordForm');
        form.elements.userName.value = user.userName;

        App.ui.bindForm(form, async (values) => {
            await App.api.post('/api/auth/change-password', {
                currentPassword: values.currentPassword,
                newPassword: values.newPassword,
                confirmNewPassword: values.confirmNewPassword
            });
            // The API ends all sessions on password change.
            App.auth.clearLocal();
            location.replace('/giris?changed=1');
        });
    });
})();