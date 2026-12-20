const target = process.env.API_PROXY_TARGET ?? 'http://127.0.0.1:5080';
export default { '/api': { target, secure: false }, '/health': { target, secure: false } };
