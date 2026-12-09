import { defineConfig, loadEnv } from 'vite';
import plugin from '@vitejs/plugin-react';
import process from 'node:process';

export default defineConfig(({ mode }) => {
    const env = loadEnv(mode, '.', '')
    return {
        plugins: [plugin()],
        server: {
            host: true,
            port: Number(process.env.PORT || env.VITE_PORT || env.PORT || 5173),
            strictPort: true,
            proxy: {
                '/api': {
                    target: process.env.VITE_API_PROXY_TARGET || env.VITE_API_PROXY_TARGET || 'http://localhost:5000',
                    changeOrigin: true,
                    secure: false,
                },
            },
        },
    }
})
