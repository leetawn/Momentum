window.momentum = {
    dotNetRef: null,
    audioCtx: null,
    noiseNodes: [],
    noiseGain: null,
    keyHandler: null,

    registerShortcuts: function (dotNetHelper) {
        this.dotNetRef = dotNetHelper;
        if (this.keyHandler) {
            window.removeEventListener('keydown', this.keyHandler);
        }

        this.keyHandler = (e) => {
            if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
                e.preventDefault();
                if (this.dotNetRef) {
                    this.dotNetRef.invokeMethodAsync('HandleToggleCommandPalette');
                }
            } else if (e.key === 'Escape') {
                if (this.dotNetRef) {
                    this.dotNetRef.invokeMethodAsync('HandleEscapeKey');
                }
            }
        };

        window.addEventListener('keydown', this.keyHandler);
    },

    unregisterShortcuts: function () {
        if (this.keyHandler) {
            window.removeEventListener('keydown', this.keyHandler);
            this.keyHandler = null;
        }
        this.dotNetRef = null;
    },

    setDocumentTitle: function (title) {
        document.title = title;
    },

    focusElementById: function (id) {
        requestAnimationFrame(() => {
            const el = document.getElementById(id);
            if (el) {
                el.focus();
            }
        });
    },

    stopAmbientNodes: function () {
        for (const node of this.noiseNodes) {
            try { if (typeof node.stop === 'function') node.stop(); } catch (_) {}
            try { node.disconnect(); } catch (_) {}
        }
        this.noiseNodes = [];
        if (this.noiseGain) {
            try { this.noiseGain.disconnect(); } catch (_) {}
            this.noiseGain = null;
        }
    },

    setAmbientVolume: function (volumeFraction) {
        if (!this.noiseGain || !this.audioCtx) return;
        const clamped = Math.max(0.02, Math.min(1.0, Number(volumeFraction) || 0.5));
        this.noiseGain.gain.setTargetAtTime(0.16 * clamped, this.audioCtx.currentTime, 0.05);
    },

    setAmbientSound: function (mode, volumeFraction) {
        try {
            this.stopAmbientNodes();

            if (!mode || mode === 'off') {
                return 'off';
            }

            const AudioContextCtor = window.AudioContext || window.webkitAudioContext;
            if (!AudioContextCtor) return 'off';

            if (!this.audioCtx) {
                this.audioCtx = new AudioContextCtor();
            }
            if (this.audioCtx.state === 'suspended') {
                this.audioCtx.resume();
            }

            const clampedVol = Math.max(0.05, Math.min(1.0, Number(volumeFraction) || 0.5));
            const masterGain = this.audioCtx.createGain();
            masterGain.gain.value = 0.16 * clampedVol;
            masterGain.connect(this.audioCtx.destination);
            this.noiseGain = masterGain;

            if (mode === 'brown') {
                const bufferSize = this.audioCtx.sampleRate * 4;
                const buffer = this.audioCtx.createBuffer(1, bufferSize, this.audioCtx.sampleRate);
                const output = buffer.getChannelData(0);
                let lastOut = 0.0;
                for (let i = 0; i < bufferSize; i++) {
                    const white = Math.random() * 2 - 1;
                    output[i] = (lastOut + (0.02 * white)) / 1.02;
                    lastOut = output[i];
                    output[i] *= 2.8;
                }

                const source = this.audioCtx.createBufferSource();
                source.buffer = buffer;
                source.loop = true;

                const filter = this.audioCtx.createBiquadFilter();
                filter.type = 'lowpass';
                filter.frequency.value = 380;

                source.connect(filter);
                filter.connect(masterGain);
                source.start(0);
                this.noiseNodes.push(source, filter);
                return 'brown';
            }

            if (mode === 'rain') {
                const bufferSize = this.audioCtx.sampleRate * 4;
                const buffer = this.audioCtx.createBuffer(1, bufferSize, this.audioCtx.sampleRate);
                const output = buffer.getChannelData(0);
                let b0 = 0, b1 = 0, b2 = 0;
                for (let i = 0; i < bufferSize; i++) {
                    const white = Math.random() * 2 - 1;
                    b0 = 0.997 * b0 + white * 0.029;
                    b1 = 0.985 * b1 + white * 0.032;
                    b2 = 0.950 * b2 + white * 0.048;
                    output[i] = (b0 + b1 + b2) * 0.9;
                }

                const source = this.audioCtx.createBufferSource();
                source.buffer = buffer;
                source.loop = true;

                const highpass = this.audioCtx.createBiquadFilter();
                highpass.type = 'highpass';
                highpass.frequency.value = 450;

                const lowpass = this.audioCtx.createBiquadFilter();
                lowpass.type = 'lowpass';
                lowpass.frequency.value = 2600;

                source.connect(highpass);
                highpass.connect(lowpass);
                lowpass.connect(masterGain);
                source.start(0);
                this.noiseNodes.push(source, highpass, lowpass);
                return 'rain';
            }

            if (mode === 'drone') {
                const filter = this.audioCtx.createBiquadFilter();
                filter.type = 'lowpass';
                filter.frequency.value = 420;
                filter.connect(masterGain);

                const osc1 = this.audioCtx.createOscillator();
                osc1.type = 'sine';
                osc1.frequency.value = 110;
                const g1 = this.audioCtx.createGain();
                g1.gain.value = 0.25;
                osc1.connect(g1);
                g1.connect(filter);

                const osc2 = this.audioCtx.createOscillator();
                osc2.type = 'sine';
                osc2.frequency.value = 165;
                const g2 = this.audioCtx.createGain();
                g2.gain.value = 0.14;
                osc2.connect(g2);
                g2.connect(filter);

                osc1.start(0);
                osc2.start(0);
                this.noiseNodes.push(osc1, osc2, g1, g2, filter);
                return 'drone';
            }

            return 'off';
        } catch (_) {
            return 'off';
        }
    },

    toggleBrownNoise: function (enable) {
        const result = this.setAmbientSound(enable ? 'brown' : 'off', 0.5);
        return result !== 'off';
    },

    downloadTextFile: function (filename, content, mimeType) {
        const blob = new Blob([content], { type: mimeType || 'text/csv;charset=utf-8;' });
        const url = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = url;
        link.download = filename || 'export.csv';
        document.body.appendChild(link);
        link.click();
        document.body.removeChild(link);
        URL.revokeObjectURL(url);
    },

    playCompletionChime: function () {
        try {
            const AudioContextCtor = window.AudioContext || window.webkitAudioContext;
            if (!AudioContextCtor) return;

            if (!this.audioCtx) {
                this.audioCtx = new AudioContextCtor();
            }
            if (this.audioCtx.state === 'suspended') {
                this.audioCtx.resume();
            }

            const now = this.audioCtx.currentTime;
            const notes = [523.25, 659.25]; // C5 -> E5 calm two-tone chime

            notes.forEach((freq, idx) => {
                const osc = this.audioCtx.createOscillator();
                const gain = this.audioCtx.createGain();
                osc.type = 'sine';
                osc.frequency.setValueAtTime(freq, now + idx * 0.16);

                gain.gain.setValueAtTime(0.001, now + idx * 0.16);
                gain.gain.exponentialRampToValueAtTime(0.08, now + idx * 0.16 + 0.03);
                gain.gain.exponentialRampToValueAtTime(0.0001, now + idx * 0.16 + 0.55);

                osc.connect(gain);
                gain.connect(this.audioCtx.destination);
                osc.start(now + idx * 0.16);
                osc.stop(now + idx * 0.16 + 0.6);
            });
        } catch (_) {}
    },

    submitAuth: async function (endpoint, payload) {
        try {
            const response = await fetch(endpoint, {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'X-Momentum-Auth': '1'
                },
                credentials: 'same-origin',
                body: JSON.stringify(payload || {})
            });

            let data = null;
            try {
                data = await response.json();
            } catch (_) {}

            if (!response.ok) {
                return {
                    ok: false,
                    error: (data && data.error) ? data.error : 'Request failed.'
                };
            }

            return {
                ok: data ? Boolean(data.ok) : true,
                error: data ? data.error : null
            };
        } catch (err) {
            return {
                ok: false,
                error: 'Network error while connecting to server.'
            };
        }
    },

    navigateHard: function (url) {
        window.location.assign(url);
    }
};

(function () {
    document.addEventListener('submit', function (e) {
        if (e.target && e.target.matches && e.target.matches('form[data-momentum-auth-form]')) {
            e.preventDefault();
        }
    }, true);
})();
