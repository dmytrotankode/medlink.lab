<template>
  <div class="room-board column items-center justify-center text-center" data-testid="queueRoomBoard">
    <div class="text-h4">{{ room.name || 'Кабінет' }}</div>
    <div data-guide-id="queue-room-current-view" v-if="room.current" class="room-number text-weight-bold" data-testid="queueRoomNumber">{{ room.current.number }}</div>
    <div v-else class="text-h4 text-grey-5 q-mt-lg">Вільно</div>
    <div v-if="room.current" class="text-h5">{{ room.current.status === 'SERVING' ? 'Обслуговується' : 'Проходьте, будь ласка' }}</div>
    <div v-if="error" class="text-h6 text-orange-3 q-mt-lg">{{ error }}</div>
  </div>
</template>

<script>
export default {
  name: 'QueueRoomBoard',
  props: { tenantId: { type: String, required: true }, id: { type: String, required: true } },
  data () { return { room: {}, error: null }; },
  created () { this.load(); this.timer = setInterval(this.load, 3000); },
  beforeDestroy () { clearInterval(this.timer); },
  methods: {
    async load () {
      try { this.room = await this.$api.queuePublicRoom(this.tenantId, this.id); this.error = null; } catch (e) {
        this.error = (e.response && e.response.status === 404) ? 'Кабінет не знайдено або чергу вимкнено' : 'Немає зв\'язку з сервером';
      }
    }
  }
};
</script>

<style scoped>
.room-board { min-height: 100vh; background: #0f2a4a; color: #fff; }
.room-number { font-size: 160px; line-height: 1.1; }
</style>
