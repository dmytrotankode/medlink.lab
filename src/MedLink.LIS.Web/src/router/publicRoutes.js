export default [
  { path: '/queue/ticket/:code', name: 'queue-ticket', meta: { title: 'Мій талон' }, component: () => import('pages/queue/QueueTicketStatus.vue'), props: true },
  { path: '/queue/:tenantId/kiosk', name: 'queue-kiosk', meta: { title: 'Електронна черга — кіоск' }, component: () => import('pages/queue/QueueKiosk.vue'), props: true },
  { path: '/queue/:tenantId/board', name: 'queue-board', meta: { title: 'Табло черги' }, component: () => import('pages/queue/QueueBoard.vue'), props: true },
  { path: '/queue/:tenantId/room/:id', name: 'queue-room', meta: { title: 'Табло кабінету' }, component: () => import('pages/queue/QueueRoomBoard.vue'), props: true },
  { path: '/critical-ack/:id', name: 'critical-ack', component: () => import('pages/portal/CriticalAck.vue'), props: true },
  { path: '/partner', name: 'partner-portal', meta: { title: 'Портал лікаря / клініки' }, component: () => import('pages/partner/PartnerPortal.vue') }
];
