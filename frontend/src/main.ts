import './assets/main.css'
import './assets/bootstrap-shop.css'
import { createPinia } from 'pinia'
import { createApp } from 'vue'
import { useAuthStore } from '@/stores/auth'
import { useCartStore } from '@/stores/cart'
import { useSettingsStore } from '@/stores/settings'
import { useThemeStore } from '@/stores/theme'
import { installUnloadFlush } from '@/services/analytics'
import i18n from '@/i18n'
import App from './App.vue'
import router from './router'

import 'bootstrap/dist/css/bootstrap.min.css'
import 'bootstrap-icons/font/bootstrap-icons.css'
// After Bootstrap, on purpose: the shop's colours and night mode override it,
// and from before it they lost every tie (see the file).
import './assets/bootstrap-theme.css'
// No Bootstrap JavaScript: its one use was the navbar's collapse, which Vue now
// drives (it could not tell that a single-page app had changed page). Every
// other interactive piece - the checkout's modal included - is Vue's own.

const app = createApp(App)

app.use(createPinia())
app.use(i18n)
app.use(router)

const cart = useCartStore()
cart.loadFromStorage()

// Day or night: already on <html> from index.html's inline script, before any
// paint. The store takes over from there and renews the visitor's cookie.
useThemeStore()

// Queued events are lost when the page unloads unless they are beaconed out,
// and the last event of a visit is usually the most interesting one.
installUnloadFlush()

// The shop's own configuration: name, branding, currency, delivery rules,
// opening hours. Started before mount but deliberately not awaited — blocking the
// first paint on a network round trip would show a blank page whenever the API is
// slow, whereas reactivity fills the real values in as soon as they land.
// load() also switches to the shop's language once the settings arrive.
const settings = useSettingsStore()

void settings.load()

// An admin's session, where this browser held one, so the navbar offers Admin
// rather than "Log in" after a reload. Not awaited either; the admin's routes
// wait for it in the router guard, which shares the same refresh.
void useAuthStore().resume()

app.mount('#app')
