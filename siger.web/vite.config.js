import { availableParallelism } from 'node:os';
import { cwd } from 'node:process';
import { defineConfig, loadEnv } from 'vite';
import plugin from '@vitejs/plugin-react';

export default defineConfig(({ command, mode, isPreview }) => {
    const localDev = command === 'serve' && mode === 'development' && !isPreview;
    const configured = loadEnv(mode, cwd(), 'VITE_').VITE_API_BASE_URL?.trim();
    const sameOriginContainer = mode === 'container' && configured === '/';
    if (command === 'build' && !sameOriginContainer && !isDeploymentUrl(configured ?? '')) {
        throw new Error('Para compilar SIGER.Web, configura VITE_API_BASE_URL con la URL HTTPS de la API, sin localhost, credenciales, consulta ni fragmento.');
    }

    return {
        plugins: [plugin()],
        ...(localDev && !configured && {
            define: { 'import.meta.env.VITE_API_BASE_URL': JSON.stringify('http://localhost:5179') },
        }),
        server: {
            port: 49338,
            strictPort: true,
        },
        test: {
            environment: 'jsdom',
            setupFiles: './src/test/setup.js',
            maxWorkers: Math.min(2, availableParallelism()),
        },
    };
});

function isDeploymentUrl(value) {
    if (!/^https:\/\//i.test(value) || /[?#\\]/.test(value)) return false;

    const url = URL.parse(value);
    if (!url || url.username || url.password) return false;

    const host = url.hostname.replace(/\.$/, '');
    return !['localhost', 'localhost.localdomain', '0.0.0.0', '[::]', '[::1]', '[::ffff:0:0]'].includes(host)
        && !host.endsWith('.localhost') && !host.startsWith('127.') && !/^\[::ffff:7f[\da-f]{2}:/.test(host);
}
