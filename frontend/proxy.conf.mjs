// Dev server proxy: the browser talks to one origin, so the refresh cookie (SameSite=Strict, path /api/v1/auth) works.
// PROTECTZ_API points elsewhere, as the browser tests do.
export default {
  '/api': { target: process.env.PROTECTZ_API ?? 'http://localhost:5080', secure: false, changeOrigin: false },
};
