window.momentum = {
    dotNetRef: null,
    audioCtx: null,
    noiseSource: null,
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

    toggleBrownNoise: function (enable) {
        try {
            if (!enable) {
                if (this.noiseSource) {
                    try { this.noiseSource.stop(); } catch (_) {}
                    this.noiseSource.disconnect();
                    this.noiseSource = null;
                }
                if (this.noiseGain) {
                    this.noiseGain.disconnect();
                    this.noiseGain = null;
                }
                return false;
            }

            const AudioContextCtor = window.AudioContext || window.webkitAudioContext;
            if (!AudioContextCtor) return false;

            if (!this.audioCtx) {
                this.audioCtx = new AudioContextCtor();
            }
            if (this.audioCtx.state === 'suspended') {
                this.audioCtx.resume();
            }

            if (this.noiseSource) {
                return true;
            }

            const bufferSize = this.audioCtx.sampleRate * 4;
            const buffer = this.audioCtx.createBuffer(1, bufferSize, this.audioCtx.sampleRate);
            const output = buffer.getChannelData(0);

            // Warm brownian noise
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

            const gain = this.audioCtx.createGain();
            gain.gain.value = 0.08;

            source.connect(filter);
            filter.connect(gain);
            gain.connect(this.audioCtx.destination);
            source.start(0);

            this.noiseSource = source;
            this.noiseGain = gain;
            return true;
        } catch (err) {
            return false;
        }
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
