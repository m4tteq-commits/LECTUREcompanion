package com.lecturecompanion.core.domain

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class RecorderStateMachineTest {

    @Test
    fun `starts idle and moves through preparing to recording`() {
        val machine = RecorderStateMachine()
        assertEquals(RecorderState.IDLE, machine.snapshot.state)

        machine.start(1_000)
        assertEquals(RecorderState.PREPARING, machine.snapshot.state)

        machine.prepared(1_500)
        assertEquals(RecorderState.RECORDING, machine.snapshot.state)
        assertEquals(0, machine.elapsedMs(1_500))
    }

    @Test
    fun `elapsed time advances only while recording`() {
        val machine = RecorderStateMachine()
        machine.start(0)
        machine.prepared(0)

        assertEquals(5_000, machine.elapsedMs(5_000))

        machine.pause(6_000)
        assertEquals(6_000, machine.elapsedMs(60_000))

        machine.resume(61_000)
        assertEquals(7_000, machine.elapsedMs(62_000))
    }

    @Test
    fun `stop from recording freezes elapsed time`() {
        val machine = RecorderStateMachine()
        machine.start(0)
        machine.prepared(0)
        machine.stop(12_500)

        assertEquals(RecorderState.FINALIZING, machine.snapshot.state)
        assertEquals(12_500, machine.snapshot.elapsedMs)

        machine.finalized(20_000)
        assertEquals(RecorderState.READY, machine.snapshot.state)
        assertEquals(12_500, machine.snapshot.elapsedMs)
    }

    @Test
    fun `automatic pause records the reason`() {
        val machine = RecorderStateMachine()
        machine.start(0)
        machine.prepared(0)

        machine.pause(2_000, PauseReason.AUDIO_FOCUS_LOST)

        assertEquals(RecorderState.PAUSED, machine.snapshot.state)
        assertEquals(PauseReason.AUDIO_FOCUS_LOST, machine.snapshot.pauseReason)
    }

    @Test
    fun `failure keeps elapsed time and can be reset`() {
        val machine = RecorderStateMachine()
        machine.start(0)
        machine.prepared(0)
        machine.fail(RecordingError.MICROPHONE_BUSY, 3_000)

        assertEquals(RecorderState.ERROR, machine.snapshot.state)
        assertEquals(RecordingError.MICROPHONE_BUSY, machine.snapshot.error)
        assertEquals(3_000, machine.snapshot.elapsedMs)

        machine.reset()
        assertEquals(RecorderState.IDLE, machine.snapshot.state)
        assertNull(machine.snapshot.error)
    }

    @Test
    fun `pause and stop are ignored in idle state`() {
        val machine = RecorderStateMachine()
        machine.pause(10)
        machine.stop(20)

        assertEquals(RecorderState.IDLE, machine.snapshot.state)
        assertEquals(0, machine.elapsedMs(30))
    }

    @Test
    fun `stop while paused preserves accumulated time`() {
        val machine = RecorderStateMachine()
        machine.start(0)
        machine.prepared(0)
        machine.pause(4_000)
        machine.stop(9_000)

        assertEquals(RecorderState.FINALIZING, machine.snapshot.state)
        assertEquals(4_000, machine.snapshot.elapsedMs)
    }

    @Test
    fun `clock skew does not produce negative elapsed time`() {
        val machine = RecorderStateMachine()
        machine.start(10_000)
        machine.prepared(10_000)
        assertTrue(machine.elapsedMs(9_000) >= 0)
    }
}
