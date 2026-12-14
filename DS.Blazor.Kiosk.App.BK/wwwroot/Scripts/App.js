
window.SetUITheme = function (pClientID) {
        let vThemeName = "Theme-BK";
        // switch (pClientID) {
        //     case 1:
        //         vThemeName = "Theme-BK"
        //         break;
        //     case 2:
        //         vThemeName = "Theme-Panarottis";
        //         break;
        //     case 4:
        //         break;
        //     default:
        //         vThemeName = "";
        //         console.warn(`Unknown client ID: ${pClientID}. Applying default theme.`);
        // }

        document.body.setAttribute('data-theme', vThemeName);
}

window.CheckInactivity = function (pDotnetHelper) {

    if (window._InactivityEventsAttached) return;
    window._InactivityEventsAttached = true;

    const vReset = ResetInactivityAfterPause(() => {
        pDotnetHelper.invokeMethodAsync('ResetInactivity');
        //console.log("ResetInactivity, Triggered");
    }, 500);

    ['click', 'mousemove', 'keydown', 'touchstart'].forEach(e => window.addEventListener(e, vReset));

    //const events = ['click', 'mousemove', 'keydown', 'touchstart'];
    //events.forEach(event => {
    //    window.addEventListener(event, () => {
    //        pDotnetHelper.invokeMethodAsync('ResetInactivity');
    //    });
    //});

}

function ResetInactivityAfterPause(pFunction, pDelayTime) {
    let vTimeout;
    return function () {
        clearTimeout(vTimeout);
        vTimeout = setTimeout(pFunction, pDelayTime);
    };
}

window.VideoHelper = {
    Play: function (pVideoID, pVideoContainerID) {
        const oVideo = document.getElementById(pVideoID);
        const oContainer = document.getElementById(pVideoContainerID);

        if (oVideo && oContainer) {
            oVideo.muted = true; // Ensure it's muted to allow autoplay
            oContainer.classList.remove('d-none');

            if (oVideo.readyState >= 2) {
                oVideo.currentTime = 0;
                oVideo.play().catch(err => {
                    console.warn("Autoplay failed:", err);
                });
            } else {
                oVideo.oncanplay = function () {
                    oVideo.currentTime = 0;
                    oVideo.play().catch(err => {
                        console.warn("Autoplay failed after ready:", err);
                    });
                    oVideo.oncanplay = null;
                };
            }
        }
    },

    Pause: function (pVideoID, pVideoContainerID) {
        const oVideo = document.getElementById(pVideoID);
        const oContainer = document.getElementById(pVideoContainerID);

        if (oVideo && oContainer) {
            oVideo.pause();
            oContainer.classList.add('d-none');
        }
    },

    IsPlaying: function (pVideoID) {
        const oVideo = document.getElementById(pVideoID);
        if (!oVideo) return false;
        return !oVideo.paused && !oVideo.ended && oVideo.readyState > 2;
    }
};

window.RegisterDotNetRef = function (pDotNetRef) {
    window._DotNetRef = pDotNetRef;
    console.log(window._DotNetRef);
};

window.PrintReceiptCallBack = function (pIsSuccess, pMessage) {
    if (window._DotNetRef) {
        window._DotNetRef.invokeMethodAsync("PrintReceiptCallBack", pIsSuccess, pMessage)
            .catch(err => console.error("Error calling C# callback:", err));
    }
}

window.PrintProofOfPaymentCallBack = function (pIsSuccess, pMessage) {
    if (window._DotNetRef) {
        window._DotNetRef.invokeMethodAsync("PrintProofOfPaymentCallBack", pIsSuccess, pMessage)
            .catch(err => console.error("Error calling C# callback:", err));
    }
}

window.FlyItemToOrder = (pItemID) => {

    const vImgDiv = document.querySelector(`#item-${pItemID} .cate-img`);
    const vCartIcon = document.querySelector('#cartIcon');

    if (!vImgDiv || !vCartIcon) return;

    // Get positions
    const vImgRect = vImgDiv.getBoundingClientRect();
    const vCartRect = vCartIcon.getBoundingClientRect();

    // Clone image
    const vImgClone = vImgDiv.cloneNode(true);
    vImgClone.style.position = 'fixed';
    vImgClone.style.top = `${vImgRect.top}px`;
    vImgClone.style.left = `${vImgRect.left}px`;
    vImgClone.style.width = `${vImgRect.width}px`;
    vImgClone.style.height = `${vImgRect.height}px`;
    vImgClone.style.zIndex = 9999;
    vImgClone.style.transition = 'all 0.7s ease-in-out';

    document.body.appendChild(vImgClone);

    requestAnimationFrame(() => {
        vImgClone.style.top = `${vCartRect.top}px`;
        vImgClone.style.left = `${vCartRect.left}px`;
        vImgClone.style.width = '20px';
        vImgClone.style.height = '20px';
        vImgClone.style.opacity = '0.5';
    });

    setTimeout(() => {
        document.body.removeChild(vImgClone);
        vCartIcon.classList.add('shake');
        setTimeout(() => {
            vCartIcon.classList.remove('shake');
        }, 400);
    }, 700);
};

window.HideModalById = (pModalID)=> {
    const oModalEl = document.getElementById(pModalID);
    if (!oModalEl) return;
    const modal = bootstrap.Modal.getInstance(oModalEl) || new bootstrap.Modal(oModalEl);
    modal.hide();
}

window.ShowMenuModal = function (pID) {
    const vEl = document.getElementById(pID);
    if (vEl) {
        const modal = bootstrap.Modal.getOrCreateInstance(vEl);
        modal.show();
    }
};

window.ScrollToExpandedItem = function (id) {
    var element = document.getElementById(id);
    if (element && element.scrollIntoView) {
        try {
            element.scrollIntoView({ behavior: 'smooth', block: 'center' });
        } catch (e) {
            element.scrollIntoView();
        }
    }
};

window.networkListener = {
    init(dotNetRef) {
        const notify = () => {
            dotNetRef.invokeMethodAsync("OnNetworkStatusChanged", navigator.onLine);
        };
        window.addEventListener('online', notify);
        window.addEventListener('offline', notify);
        return navigator.onLine;
    }
};

window.ShowToast = function (pToastID, pMessage, pDelay) {
    const oToastEl = document.getElementById(pToastID);
    if (!oToastEl) return;
    oToastEl.querySelector('#basketToastMessage').textContent = pMessage;
    const oOld = bootstrap.Toast.getInstance(oToastEl);
    if (oOld) oOld.dispose();
    new bootstrap.Toast(oToastEl, { delay: pDelay || 2500 }).show();
};