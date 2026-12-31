' MACHINE CODE IN ONE REM LINE
' The first line of a Spectrum program is at 23755, so the text of a REM there is at 23760.
' The compiler leaves it at that address. All the ways of calling it below therefore still work.
'
'   23760  21 00 58     LD HL,22528     ; colour the screen yellow
'          11 01 58     LD DE,22529
'          01 FF 02     LD BC,767
'          36 30        LD (HL),48
'          ED B0        LDIR
'          C9           RET
'   23776  01 D2 04     LD BC,1234      ; USR gives the number in BC
'          C9           RET
'   23792  01 E8 FD     LD BC,65000     ; up to 65535, never negative
'          C9           RET
1 REM {0x21005811015801FF023630EDB0C9000001D204C900000000000000000000000001E8FDC9}
10 CLS : RANDOMIZE USR 23760
20 PRINT "Fixed address:   ";USR 23776
30 LET base=23760: PRINT "Base + offset:   ";USR (base+32)
40 LET sum=0: FOR i=1 TO 2: LET sum=sum+USR (23760+i*16): NEXT i
50 PRINT "Worked out:      ";sum
60 LET prog=PEEK 23635+256*PEEK 23636: PRINT "From PROG:       ";USR (prog+21)
