export const SIGN_WIDGET_PARENT_ID = 'sign-global-widget';
export const SIGN_WIDGET_ID = 'sign-widget';
export const SIGN_WIDGET_URI = 'https://eu.iit.com.ua/sign-widget/v20240301_new/';
let signWidget = null;
let parentCurrentId = null;

export const WIDGET_INITIAL_STYLES = {
  position: 'absolute',
  top: 0,
  left: 0,
  width: 0,
  height: 0,
  zIndex: -2000,
  opacity: 0,
  pointerEvents: 'none',
  visibility: 'hidden'
};

export const initializeSignWidgetFrame = () => {
  if (signWidget || !window.FrameEndUser) return;
  signWidget = new window.FrameEndUser(SIGN_WIDGET_PARENT_ID, SIGN_WIDGET_ID, SIGN_WIDGET_URI, window.FrameEndUser.FormType.ReadPKey);
};

export const destroySignWidgetFrame = () => {
  if (signWidget) {
    signWidget.destroy();
    signWidget = null;
  }
};

const widgetResize = () => {
  if (signWidget) {
    const parentElement = document.getElementById(SIGN_WIDGET_PARENT_ID);
    const element = document.getElementById(parentCurrentId);
    if (!parentElement || !element) return;
    const size = element.getBoundingClientRect();
    parentElement.style.left = `${size.x}px`;
    parentElement.style.top = `${size.y}px`;
    parentElement.style.width = `${size.width}px`;
    parentElement.style.height = `${size.height}px`;
    parentElement.style.pointerEvents = 'auto';
    parentElement.style.visibility = 'visible';
    parentElement.style.opacity = '1';
    parentElement.style.zIndex = '8000';
    return;
  }
  initializeSignWidgetFrame();
};

export const signGlobalWidget = {
  signWidget: () => signWidget,
  appearingSignWidgetFrame: parentElementId => {
    parentCurrentId = parentElementId;
    widgetResize();
    window.addEventListener('resize', widgetResize);
  },
  disappearingSignWidgetFrame: (resetKey = true) => {
    window.removeEventListener('resize', widgetResize);
    const parentElement = document.getElementById(SIGN_WIDGET_PARENT_ID);
    if (!parentElement || !signWidget) return;
    parentElement.style.left = '0px';
    parentElement.style.top = '0px';
    parentElement.style.width = '0px';
    parentElement.style.height = '0px';
    parentElement.style.zIndex = '-2000';
    parentElement.style.pointerEvents = 'none';
    parentElement.style.visibility = 'hidden';
    parentElement.style.opacity = '0';
    if (resetKey) signWidget.ResetPrivateKey();
  },
  resetKey: () => {
    if (!signWidget) return;
    signWidget.ResetPrivateKey();
  }
};
