package dev.ordex
import org.junit.Assert.*
import org.junit.Test

class CoreTest {
    @Test fun excludesBarsAndTracksMonitorGeometry(){
        val g=Viewport(720f,1440f,1920f/1080)
        assertNull(g.map(0f,0f))
        assertEquals(.5f,g.map(360f,720f)!!.first,.0001f)
        assertEquals(.5f,g.map(360f,720f)!!.second,.0001f)
        val rotated=Viewport(1440f,720f,4f/3)
        assertNull(rotated.map(20f,360f))
        assertEquals(1f,rotated.map(1200f,360f)!!.first,.0001f)
    }
    @Test fun pinchKeepsFocalPointAndClampsZoom(){
        val g=Viewport(1920f,1080f,16f/9)
        val pt=g.map(400f,300f)!!
        val next=g.pinch(400f,300f,2f,0f,0f)
        assertEquals(pt,next.map(400f,300f))
        assertEquals(5f,next.pinch(120f,100f,20f,0f,0f).zoom,.01f)
        assertEquals(g,next.pinch(20f,10f,.1f,0f,0f))
    }
    @Test fun networkScope(){
        listOf("127.0.0.1","8.8.8.8","169.254.1.1","172.32.0.1","10.1.2.3/4","10.02.1.2","::1","10.20.30.999").forEach{assertFalse(privateIP(it))}
        listOf("192.168.1.5","172.16.0.1","10.2.2.2").forEach{assertTrue(privateIP(it))}
    }
    @Test fun keyboard(){
        assertEquals(listOf(17,16,83),hotkey("Ctrl+Shift+S"))
        assertEquals(listOf(18,115),hotkey("alt+F4"))
        assertEquals(listOf(91,76),hotkey("Win+L"))
        assertThrows(IllegalArgumentException::class.java){hotkey("Ctrl+Invalid")}
    }
}
