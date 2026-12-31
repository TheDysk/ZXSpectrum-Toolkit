' MACHINE CODE IN A CODE BLOCK ON THE TAPE
' The program loads its machine code itself. #BLOCK puts the block on the tape after the program. It can also take a file:
'     #BLOCK mcode,50000,"mcode.bin"
' If you open a tape instead of a listing, #BLOCKS "game.tap" is added for you, and brings all of its blocks along.
'
'   50000  LD HL,message : print it with RST 16 : LD BC,50000 : RET
#BLOCK mcode,50000
21 5F C3 7E B7 28 04 D7 23 18 F8 01 50 C3 C9 4C
6F 61 64 65 64 20 66 72 6F 6D 20 74 61 70 65 0D
00
#END
10 CLEAR 49999
20 LOAD "mcode"CODE
30 PRINT "USR gave ";USR 50000
